using LmpClient.Base;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Message.Data.Voice;
using LmpCommon.Message.Interface;
using LmpCommon.Voice;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LmpClient.Systems.Voice
{
    /// <summary>
    /// The players talk to each other, see docs/design/voice.md. Until the player turns voice on, nothing here runs and the microphone stays closed.
    /// </summary>
    public class VoiceSystem : MessageSystem<VoiceSystem, VoiceMessageSender, VoiceMessageHandler>
    {
        #region Fields & properties

        private const float SecondsWithoutPlaces = 10;

        private readonly ConcurrentDictionary<string, float> _volumes = new ConcurrentDictionary<string, float>();
        private readonly List<string> _speakers = new List<string>();

        private volatile VoiceMixer _mixer;
        private VoiceInput _input;
        private bool _onlyMyAgency;
        private bool _wasAway;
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
        public Func<bool> HasFocus { get; set; } = () => Application.isFocused;

        public override string SystemName { get; } = nameof(VoiceSystem);

        /// <summary>
        /// The host can turn voice off for everybody
        /// </summary>
        public static bool IsAllowed => SettingsSystem.ServerSettings.Voice;

        public bool IsOn => _mixer != null;

        public bool MicrophoneIsOpen => _input?.IsOpen ?? false;

        /// <summary>
        /// The others hear this player
        /// </summary>
        public bool IsSending => _input?.IsSending ?? false;

        public MicrophoneProblem Problem => _input?.Problem ?? MicrophoneProblem.None;

        /// <summary>
        /// How loud it is at the microphone, to choose the threshold
        /// </summary>
        public float Decibels => _input?.Decibels ?? VoiceRecorder.Silence;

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
            _input.Update(Time.realtimeSinceStartup, Wishes);
        }

        private void TurnOn()
        {
            foreach (var player in Settings.VoicePlayers) _volumes[player.Name] = VolumeOf(player);
            _mixer = new VoiceMixer(() => new OpusVoiceDecoder(), player => _volumes.TryGetValue(player, out var volume) ? volume : 1);
            _input = new VoiceInput(Microphone, rate => new RecorderThread(MessageSender.SendSound, rate), text => LunaLog.LogWarning($"[LMP]: {text}"));
            _wasAway = false;
            Application.focusChanged += FocusChanged;
            Speakers.Open(_mixer.Read);
            SendState();
            LunaLog.Log("[LMP]: Voice is on");
        }

        private void TurnOff()
        {
            _mixer = null;
            _speakers.Clear();
            Application.focusChanged -= FocusChanged;
            var input = _input;
            _input = null;
            input?.Close();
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

        private VoiceWishes Wishes
        {
            get
            {
                // Without "simulate in background" the game stands still meanwhile, and this may be the first it hears of it.
                var stayed = !_wasAway;
                _wasAway = false;
                return new VoiceWishes
                {
                    Microphone = Settings.VoiceMicrophone,
                    OpenMicrophone = Settings.VoiceMode == VoiceMode.OpenMicrophone,
                    Threshold = Settings.VoiceThreshold,
                    HoldsKey = IsKeyHeld(Key) && !IsTyping,
                    HasFocus = stayed && HasFocus(),
                    OnlyMyAgency = Settings.VoiceOnlyMyAgency
                };
            }
        }

        private void FocusChanged(bool focus) => _wasAway |= !focus;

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
        private static bool IsTyping => Key < KeyCode.UpArrow && (GUIUtility.keyboardControl != 0 || TypesInKsp);

        /// <summary>
        /// For example the name of a craft or the search for parts. KSP has two kinds of fields.
        /// </summary>
        private static bool TypesInKsp
        {
            get
            {
                var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
                return selected != null && (selected.TryGetComponent<TMP_InputField>(out var field) && field.isFocused ||
                                            selected.TryGetComponent<InputField>(out var oldField) && oldField.isFocused);
            }
        }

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
