using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using HarmonyLib;
using LmpClient.Localization;
using LmpClient.Network;
using LmpClient.Systems.Aboard;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.Voice;
using LmpClient.Windows.Voice;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Voice;
using LmpCommon.Message.Interface;
using LmpCommon.Voice;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// Voice on a machine without microphone and sound card: a tone instead of a player who speaks, and a recording instead of ears.
    /// </summary>
    internal static class VoiceCommands
    {
        private const double Amplitude = 0.2;
        private const int MostSeconds = 30;

        private static readonly FakeMicrophone Mouth = new FakeMicrophone();
        private static readonly FakeSpeakers Ears = new FakeSpeakers();
        private static readonly object Lock = new object();
        private static readonly List<Piece> Heard = new List<Piece>();
        private static bool _holdsKey;
        private static bool _hasFocus = true;
        private static bool _wantsToType;

        /// <summary>
        /// What the microphone heard before this moment is a secret, and sounds different
        /// </summary>
        private static float _secretUntil;

        private static readonly List<float> Frames = new List<float>();
        private static int _collections;
        private static DateTime? _began;
        private static int _sent, _received, _states, _unityCalls;
        private static double _encoding, _decoding;
        private static int _encoded, _decoded;

        private struct Piece
        {
            public DateTime Time;
            public double Left, Right, Low, Secret;
        }

        private static VoiceSystem Voice => VoiceSystem.Singleton;

        public static object Run(string[] args)
        {
            var settings = SettingsSystem.CurrentSettings;
            switch (args[0])
            {
                case "on":
                    Voice.Microphone = Mouth;
                    Voice.Speakers = args.Contains("unity") ? (ISpeakers)new UnitySpeakers() : Ears;
                    Voice.IsKeyHeld = _ => _holdsKey;
                    Voice.HasFocus = () => _hasFocus;
                    settings.VoiceMode = args.Contains("open") ? VoiceMode.OpenMicrophone : VoiceMode.HoldKey;
                    settings.Voice = true;
                    return null;
                case "off":
                    settings.Voice = false;
                    return null;
                case "real": // as a player would, with what this machine has
                    Voice.Microphone = new UnityMicrophone();
                    Voice.Speakers = new UnitySpeakers();
                    settings.Voice = true;
                    return Voice.Microphone.Names;
                case "talk":
                    HoldKey(bool.Parse(args[1]));
                    return null;
                case "freeze": // The key is pressed at the end of it.
                    Thread.Sleep(800);
                    HoldKey(true);
                    Thread.Sleep(100);
                    return null;
                case "focus":
                    _hasFocus = bool.Parse(args[1]);
                    _secretUntil = _hasFocus ? Time.realtimeSinceStartup : float.MaxValue;
                    return null;
                case "microphone":
                    settings.VoiceMicrophone = args.Length > 1 ? args[1] : "";
                    return null;
                case "key":
                    settings.VoiceKey = args[1];
                    return null;
                case "type": // in the name of the craft
                    _wantsToType = bool.Parse(args[1]);
                    if (!_wantsToType) EditorLogic.fetch.shipNameField.DeactivateInputField(); // It stays selected, as after Enter.
                    // A new install shows what is new in KSP, and nobody can type until that is closed.
                    foreach (var name in InputLockManager.lockStack.Where(l => ((ControlTypes)l.Value & ControlTypes.EDITOR_EDIT_NAME_FIELDS) != 0).Select(l => l.Key).ToList())
                        InputLockManager.RemoveControlLock(name);
                    return null;
                case "secret":
                    _secretUntil = bool.Parse(args[1]) ? float.MaxValue : 0;
                    return null;
                case "turn":
                    Turn(float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture));
                    return null;
                case "frames":
                    return FramesSinceLastTime();
                case "loudness":
                    Mouth.Loudness = float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture);
                    return null;
                case "onlymine":
                    settings.VoiceOnlyMyAgency = bool.Parse(args[1]);
                    return null;
                case "volume":
                    Voice.SetVolume(args[1], float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture), bool.Parse(args[3]));
                    return null;
                case "window":
                    LocalizationContainer.LoadLanguage(args[2]);
                    VoiceWindow.Singleton.Display = bool.Parse(args[1]);
                    return null;
                case "listen":
                    lock (Lock) Heard.Clear();
                    return null;
                case "heard":
                    return WhatWasHeard();
                case "state":
                    return State();
                case "where":
                    return Where(args[1]);
                default:
                    throw new ArgumentException(args[0]);
            }
        }

        private static void HoldKey(bool hold)
        {
            _holdsKey = hold;
            _began = hold ? DateTime.UtcNow : (DateTime?)null;
            if (hold && _secretUntil < float.MaxValue) _secretUntil = Time.realtimeSinceStartup;
        }

        /// <summary>
        /// The camera outside, or the head of the kerbal inside, in degrees to the right of where it began
        /// </summary>
        private static void Turn(float degrees)
        {
            if (IsInside) AccessTools.Field(typeof(InternalCamera), "currentRot").SetValue(InternalCamera.Instance, degrees);
            else FlightCamera.CamHdg = degrees * Mathf.Deg2Rad;
        }

        private static bool IsInside => CameraManager.Instance != null && CameraManager.Instance.currentCameraMode == CameraManager.CameraMode.IVA;

        internal static void CountFrame()
        {
            if (Frames.Count < 100000) Frames.Add(Time.unscaledDeltaTime * 1000);
            if (!_wantsToType || !HighLogic.LoadedSceneIsEditor || !EditorLogic.fetch.shipNameField.IsInteractable()) return;
            EditorLogic.fetch.shipNameField.ActivateInputField();
            _wantsToType = false;
        }

        private static object FramesSinceLastTime()
        {
            var frames = Frames.Skip(1).OrderBy(f => f).ToList();
            var collections = GC.CollectionCount(0);
            var result = new Dictionary<string, object>
            {
                ["frames"] = frames.Count,
                ["mean"] = frames.Count == 0 ? 0 : frames.Average(),
                ["slowest"] = frames.Count == 0 ? 0 : frames[(int)(frames.Count * 0.99)],
                ["longest"] = frames.LastOrDefault(),
                ["collections"] = collections - _collections,
            };
            Frames.Clear();
            _collections = collections;
            return result;
        }

        private static object State() => new Dictionary<string, object>
        {
            ["allowed"] = VoiceSystem.IsAllowed,
            ["on"] = Voice.IsOn,
            ["microphone"] = Voice.MicrophoneIsOpen,
            ["sends"] = Voice.IsSending,
            ["decibels"] = Voice.Decibels,
            ["problem"] = Voice.Problem.ToString(),
            ["unityHasFocus"] = Application.isFocused,
            ["typing"] = AccessTools.Property(typeof(VoiceSystem), "IsTyping").GetValue(null, null),
            ["speakers"] = Voice.WhoSpeaks.ToList(),
            ["speakersOpen"] = Ears.IsOpen || GameObject.Find("LMP voice") != null,
            ["sent"] = _sent,
            ["states"] = _states,
            ["received"] = _received,
            ["unityCalls"] = _unityCalls,
            ["encoding"] = _encoded == 0 ? 0 : _encoding / _encoded,
            ["decoding"] = _decoded == 0 ? 0 : _decoding / _decoded,
            ["began"] = _began?.Ticks / TimeSpan.TicksPerMillisecond,
        };

        /// <summary>
        /// How far away the kerbal of another player is, and how much of that is to the right on the screen. Aboard from part to part.
        /// </summary>
        private static object Where(string player)
        {
            Vector3 PlaceOf(string kerbal) => FlightGlobals.VesselsLoaded.SelectMany(v => v.parts).First(p => p.protoModuleCrew.Any(k => k.name == kerbal)).transform.position;

            var vessel = FlightGlobals.ActiveVessel;
            var there = vessel.isEVA
                ? FlightGlobals.VesselsLoaded.First(v => v.isEVA && LockSystem.LockQuery.GetControlLockOwner(v.id) == player).transform.position
                : PlaceOf(AboardSystem.Singleton.Others[player].KerbalName);
            if (IsInside)
            {
                var place = InternalCamera.Instance.transform.InverseTransformPoint(InternalSpace.WorldToInternal(there));
                return new Dictionary<string, object> { ["distance"] = place.magnitude, ["right"] = place.x };
            }

            var here = vessel.isEVA ? vessel.transform.position : PlaceOf(AboardSystem.Singleton.OwnKerbal);
            var camera = FlightCamera.fetch.mainCamera.transform;
            return new Dictionary<string, object>
            {
                ["distance"] = Vector3.Distance(here, there),
                ["right"] = camera.InverseTransformPoint(there).x - camera.InverseTransformPoint(here).x,
            };
        }

        /// <summary>
        /// Relative to what was said, in pieces of 20 ms. "first" is the time of the first sound.
        /// </summary>
        private static object WhatWasHeard()
        {
            lock (Lock)
            {
                var sound = Heard.Where(p => p.Left + p.Right > 0.02).ToList();
                var between = sound.Count == 0 ? new List<Piece>() : Heard.Where(p => p.Time >= sound[0].Time && p.Time <= sound[sound.Count - 1].Time).ToList();
                double Middle(Func<Piece, double> of) => sound.Count == 0 ? 0 : sound.Select(of).OrderBy(v => v).ElementAt(sound.Count / 2);
                return new Dictionary<string, object>
                {
                    ["pieces"] = Heard.Count,
                    ["sound"] = sound.Count,
                    ["gaps"] = between.Count - sound.Count,
                    ["left"] = Middle(p => p.Left),
                    ["right"] = Middle(p => p.Right),
                    ["low"] = Middle(p => p.Low),
                    ["secret"] = Heard.Count(p => p.Secret > 0.2 && p.Secret > p.Left),
                    ["first"] = sound.Count == 0 ? (long?)null : sound[0].Time.Ticks / TimeSpan.TicksPerMillisecond,
                };
            }
        }

        private static void Listen(float[] data, int channels, int rate)
        {
            var right = Math.Min(1, channels - 1);
            var piece = new Piece
            {
                Time = DateTime.UtcNow,
                Left = Tone.AmplitudeOf(Tone.HighHz, data, 0, channels, rate) / Amplitude,
                Right = Tone.AmplitudeOf(Tone.HighHz, data, right, channels, rate) / Amplitude,
                Low = Tone.AmplitudeOf(Tone.LowHz, data, 0, channels, rate) / Amplitude,
                Secret = Tone.AmplitudeOf(Tone.SecretHz, data, 0, channels, rate) / Amplitude,
            };
            lock (Lock)
            {
                Heard.Add(piece);
                if (Heard.Count > MostSeconds * 50) Heard.RemoveAt(0);
            }
        }

        private class FakeMicrophone : IMicrophone
        {
            private readonly Tone _tone = new Tone(VoiceFormat.SampleRate, Amplitude);
            private float _heardUntil;

            public float Loudness = 1;
            public string[] Names => new[] { "Tone" };
            public bool IsOpen { get; private set; }
            public int Rate => VoiceFormat.SampleRate;
            public int Position => (int)(Time.realtimeSinceStartup % 1 * Rate);

            public MicrophoneAnswer Open(string name)
            {
                if (name != "" && !Names.Contains(name)) return MicrophoneAnswer.Missing;
                Skip();
                IsOpen = true;
                return MicrophoneAnswer.Opened;
            }

            public void Close() => IsOpen = false;

            public void Skip() => _heardUntil = Time.realtimeSinceStartup;

            public bool Read(float[] buffer)
            {
                var length = (float)buffer.Length / Rate;
                if (Time.realtimeSinceStartup < _heardUntil + length) return false;
                // The same as the clip of a second that the real one records into
                if (Time.realtimeSinceStartup > _heardUntil + 1) _heardUntil = Time.realtimeSinceStartup - 1;
                _tone.Fill(buffer, _heardUntil < _secretUntil);
                _heardUntil += length;
                for (var i = 0; i < buffer.Length; i++) buffer[i] *= Loudness;
                return true;
            }
        }

        /// <summary>
        /// Asks for the next samples as regularly as a sound card does, whatever the game is doing
        /// </summary>
        private class FakeSpeakers : ISpeakers
        {
            private const int Channels = 2;
            private volatile Play _play;

            public bool IsOpen => _play != null;

            public void Open(Play play)
            {
                _play = play;
                new Thread(() =>
                {
                    var data = new float[VoiceFormat.FrameSamples * Channels];
                    var clock = Stopwatch.StartNew();
                    for (long count = 1; _play == play; count++)
                    {
                        play(data, Channels, VoiceFormat.SampleRate);
                        Listen(data, Channels, VoiceFormat.SampleRate);
                        var wait = count * VoiceFormat.FrameMs - clock.ElapsedMilliseconds;
                        if (wait > 0) Thread.Sleep((int)wait);
                    }
                }) { IsBackground = true }.Start();
            }

            public void Close() => _play = null;
        }

        [HarmonyPatch(typeof(NetworkSender), nameof(NetworkSender.QueueOutgoingMessage))]
        private static class CountSent
        {
            private static void Prefix(IMessageBase message)
            {
                if (!(message is VoiceCliMsg)) return;
                if (message.Data is VoiceSoundMsgData) Interlocked.Increment(ref _sent);
                else Interlocked.Increment(ref _states);
            }
        }

        [HarmonyPatch(typeof(VoiceSystem), nameof(VoiceSystem.EnqueueMessage))]
        private static class CountReceived
        {
            private static void Prefix() => Interlocked.Increment(ref _received);
        }

        [HarmonyPatch(typeof(VoiceOutput), nameof(VoiceOutput.OnAudioFilterRead))]
        private static class ListenToUnity
        {
            private static void Postfix(float[] data, int channels)
            {
                Interlocked.Increment(ref _unityCalls);
                Listen(data, channels, AudioSettings.outputSampleRate);
            }
        }

        [HarmonyPatch(typeof(OpusVoiceEncoder), nameof(OpusVoiceEncoder.Encode))]
        private static class TimeOfEncoding
        {
            private static void Prefix(out Stopwatch __state) => __state = Stopwatch.StartNew();

            private static void Postfix(Stopwatch __state)
            {
                _encoding += __state.Elapsed.TotalMilliseconds;
                _encoded++;
            }
        }

        [HarmonyPatch(typeof(OpusVoiceDecoder), nameof(OpusVoiceDecoder.Decode))]
        private static class TimeOfDecoding
        {
            private static void Prefix(out Stopwatch __state) => __state = Stopwatch.StartNew();

            private static void Postfix(Stopwatch __state)
            {
                _decoding += __state.Elapsed.TotalMilliseconds;
                _decoded++;
            }
        }
    }
}
