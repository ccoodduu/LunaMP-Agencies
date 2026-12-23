using LmpClient.Base;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Message.Data.Voice;
using LmpCommon.Message.Interface;
using LmpCommon.Voice;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.Voice
{
    /// <summary>
    /// The players talk to each other, see docs/design/voice.md. Until the player turns voice on, nothing here runs and the microphone stays closed.
    /// </summary>
    public class VoiceSystem : MessageSystem<VoiceSystem, VoiceMessageSender, VoiceMessageHandler>
    {
        #region Fields & properties

        /// <summary>
        /// Players let go of the key while they say the last word
        /// </summary>
        private const float SecondsAfterKey = 0.2f;

        private const float SecondsUntilNextTry = 5;
        private const float SecondsWithoutPlaces = 10;

        private readonly ConcurrentDictionary<string, float> _volumes = new ConcurrentDictionary<string, float>();
        private readonly List<string> _speakers = new List<string>();

        private volatile VoiceMixer _mixer;
        private RecorderThread _recorder;
        private bool _onlyMyAgency;
        private string _microphone;
        private float _nextTry;
        private float _keyHeldAt;
        private float _placesFrom;

        /// <summary>
        /// Voice stays off until the player joins the next time
        /// </summary>
        private bool _hasFailed;

        /// <summary>
        /// The tests put others here, before voice is turned on
        /// </summary>
        public IMicrophone Microphone { get; set; } = new UnityMicrophone();

        public ISpeakers Speakers { get; set; } = new UnitySpeakers();
        public Func<KeyCode, bool> IsKeyHeld { get; set; } = Input.GetKey;

        public override string SystemName { get; } = nameof(VoiceSystem);

        /// <summary>
        /// The host can turn voice off for everybody
        /// </summary>
        public static bool IsAllowed => SettingsSystem.ServerSettings.Voice;

        public bool IsOn => _mixer != null;

        public bool MicrophoneIsOpen => _recorder != null;

        public bool IsSending { get; private set; }

        /// <summary>
        /// How loud it is at the microphone, to choose the threshold
        /// </summary>
        public float Decibels => _recorder?.Decibels ?? VoiceRecorder.Silence;

        /// <summary>
        /// Who can be heard right now, without the ones that the player muted
        /// </summary>
        public IReadOnlyList<string> WhoSpeaks => _speakers;

        private static SettingStructure Settings => SettingsSystem.CurrentSettings;

        #endregion

        #region Base overrides

        /// <summary>
        /// A voice goes on while the game loads
        /// </summary>
        protected override bool ProcessMessagesInUnityThread => false;

        public override void EnqueueMessage(IServerMessageBase msg)
        {
            MessageHandler.HandleMessage(msg);
            msg.Recycle();
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();
            _hasFailed = false;
            SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, RunOrGiveUp));
            SetupRoutine(new RoutineDefinition(50, RoutineExecution.Update, FindSpeakers));
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            if (IsOn) TurnOff();
        }

        #endregion

        #region On and off

        /// <summary>
        /// An error in a system ends the connection, but a strange microphone is no reason for that.
        /// </summary>
        private void RunOrGiveUp()
        {
            try
            {
                Run();
            }
            catch (Exception e)
            {
                _hasFailed = true;
                LunaLog.LogError($"[LMP]: Voice is off until you join again: {e}");
            }
        }

        private void Run()
        {
            var wanted = Settings.Voice && IsAllowed && !_hasFailed;
            if (wanted && !IsOn)
            {
                TurnOn();
            }
            else if (!wanted && IsOn)
            {
                TurnOff();
                MessageSender.SendState(false, false);
            }

            if (!IsOn) return;
            if (_onlyMyAgency != Settings.VoiceOnlyMyAgency) SendState();
            CheckMicrophone();
            if (MicrophoneIsOpen) Record();
        }

        private void TurnOn()
        {
            foreach (var player in Settings.VoicePlayers) _volumes[player.Name] = VolumeOf(player);
            _mixer = new VoiceMixer(() => new OpusVoiceDecoder(), player => _volumes.TryGetValue(player, out var volume) ? volume : 1);
            _nextTry = 0;
            Speakers.Open(_mixer.Read);
            SendState();
            LunaLog.Log("[LMP]: Voice is on");
        }

        private void TurnOff()
        {
            _mixer = null;
            _speakers.Clear();
            CloseMicrophone();
            Speakers.Close();
            LunaLog.Log("[LMP]: Voice is off");
        }

        private void SendState()
        {
            _onlyMyAgency = Settings.VoiceOnlyMyAgency;
            MessageSender.SendState(true, _onlyMyAgency);
        }

        #endregion

        #region Speaking

        private void CheckMicrophone()
        {
            var sameOne = _microphone == Settings.VoiceMicrophone;
            if (MicrophoneIsOpen && Microphone.IsOpen && !_recorder.HasFailed && sameOne) return;
            CloseMicrophone();
            if (sameOne && Time.realtimeSinceStartup < _nextTry) return;

            _nextTry = Time.realtimeSinceStartup + SecondsUntilNextTry;
            _microphone = Settings.VoiceMicrophone;
            if (Microphone.Open(_microphone)) _recorder = new RecorderThread(MessageSender.SendSound, Microphone.Rate);
        }

        private void CloseMicrophone()
        {
            if (!MicrophoneIsOpen) return;
            _recorder.Stop();
            _recorder = null;
            IsSending = false;
            Microphone.Close();
        }

        private void Record()
        {
            var open = Settings.VoiceMode == VoiceMode.OpenMicrophone;
            if (IsKeyHeld(Key) && !IsTyping) _keyHeldAt = Time.realtimeSinceStartup;
            if (!open && Time.realtimeSinceStartup > _keyHeldAt + SecondsAfterKey)
            {
                Microphone.Skip();
                if (IsSending) _recorder.EndSpeech();
                IsSending = false;
                return;
            }

            var piece = _recorder.NewPiece();
            for (; Microphone.Read(piece); piece = _recorder.NewPiece()) _recorder.Add(piece, open ? Settings.VoiceThreshold : (float?)null);
            _recorder.Discard(piece);
            IsSending = !open || _recorder.Sends;
        }

        private static string _nameOfKey;
        private static KeyCode _key;

        public static KeyCode Key
        {
            get
            {
                // Asked for in every frame, and Mono looks through all the names each time.
                if (_nameOfKey == Settings.VoiceKey) return _key;
                _nameOfKey = Settings.VoiceKey;
                return _key = Enum.TryParse(_nameOfKey, out KeyCode key) ? key : KeyCode.RightControl;
            }
        }

        /// <summary>
        /// A letter in a text is not the key to talk. Every key from the arrows on writes nothing.
        /// </summary>
        private static bool IsTyping => Key < KeyCode.UpArrow && GUIUtility.keyboardControl != 0;

        #endregion

        #region Hearing

        internal void Hear(VoiceSoundMsgData sound) => _mixer?.Receive(sound.PlayerName, sound.Number, sound.SpeechBegins, sound.Frames);

        private void FindSpeakers() => _mixer?.Update(PlaceOf, _speakers);

        private VoicePlace PlaceOf(string player)
        {
            if (Time.realtimeSinceStartup < _placesFrom) return VoicePlace.OnRadio;
            try
            {
                return VoicePlaces.Of(player);
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Everybody is on the radio for {SecondsWithoutPlaces} s: {e}");
                _placesFrom = Time.realtimeSinceStartup + SecondsWithoutPlaces;
                return VoicePlace.OnRadio;
            }
        }

        public float GetVolume(string player) => Find(player)?.Volume ?? 1;

        public bool IsMuted(string player) => Find(player)?.Muted ?? false;

        public void SetVolume(string player, float volume, bool muted)
        {
            var known = Find(player);
            if (known == null) Settings.VoicePlayers.Add(known = new VoicePlayer { Name = player });
            known.Volume = volume;
            known.Muted = muted;
            _volumes[player] = VolumeOf(known);
        }

        private static float VolumeOf(VoicePlayer player) => player.Muted ? 0 : player.Volume;

        private static VoicePlayer Find(string player) => Settings.VoicePlayers.FirstOrDefault(p => p.Name == player);

        #endregion
    }
}
