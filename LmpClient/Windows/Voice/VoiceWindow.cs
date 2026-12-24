using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.Status;
using LmpClient.Systems.Voice;
using LmpCommon.Enums;
using LmpCommon.Voice;
using System;
using System.Linq;
using UnityEngine;

namespace LmpClient.Windows.Voice
{
    /// <summary>
    /// Everything about voice: whether, how and with whom to talk. Also in the main menu, for who wants to choose before.
    /// </summary>
    public class VoiceWindow : Window<VoiceWindow>
    {
        private const float WindowWidth = 380;
        private const float SecondsBetweenLooks = 2;
        private const float LoudestVolume = 2;
        private const float LowestThreshold = -70;
        private const float HighestThreshold = -10;
        private const string LockName = "LMP_VoiceLock";

        private static GUIStyle _text;
        private static bool _choosesKey;
        private static bool _unsaved;
        private static string[] _microphones = new string[0];
        private static float _looked = -SecondsBetweenLooks;
        private static bool _display;

        private static VoiceSystem System => VoiceSystem.Singleton;
        private static SettingStructure Settings => SettingsSystem.CurrentSettings;
        private static VoiceText Text => LocalizationContainer.VoiceText;

        public override bool Display
        {
            get => base.Display && _display;
            set => base.Display = _display = value;
        }

        public override void SetStyles()
        {
            WindowRect = new Rect(Screen.width / 2f - WindowWidth / 2, Screen.height * 0.2f, WindowWidth, 0);
            MoveRect = new Rect(0, 0, int.MaxValue, TitleHeight);
            _text = new GUIStyle(Skin.label) { wordWrap = true };
        }

        public override void OnHide()
        {
            base.OnHide();
            _choosesKey = false;
        }

        public override void Update()
        {
            base.Update();
            if (Display && _choosesKey) ChooseKey();
        }

        protected override void DrawGui()
        {
            // The height follows the content, which changes with the choices.
            if (Event.current.type == EventType.Layout) WindowRect.height = 0;
            WindowRect = FixWindowPos(GUILayout.Window(6742 + MainSystem.WindowOffset, WindowRect, DrawContent, Text.Title, GUILayout.Width(WindowWidth)));
        }

        protected override void DrawWindowContent(int windowId)
        {
            GUILayout.BeginVertical();
            GUI.DragWindow(MoveRect);
            if (!VoiceSystem.IsAllowed) GUILayout.Label(Text.NotAllowed, _text);
            Set(Settings.Voice, GUILayout.Toggle(Settings.Voice, Text.TakePart), v => Settings.Voice = v);
            if (Settings.Voice)
            {
                DrawSpeaking();
                Set(Settings.VoiceOnlyMyAgency, GUILayout.Toggle(Settings.VoiceOnlyMyAgency, Text.OnlyMyAgency), v => Settings.VoiceOnlyMyAgency = v);
                if (Settings.VoiceOnlyMyAgency) GUILayout.Label(Text.OnlyMyAgencyMeans, _text);
                if (MainSystem.NetworkState >= ClientState.Running) DrawPlayers();
            }

            GUILayout.EndVertical();
            if (_unsaved && GUIUtility.hotControl == 0)
            {
                _unsaved = false;
                SettingsSystem.SaveSettings();
            }
        }

        private static void DrawSpeaking()
        {
            Set((int)Settings.VoiceMode, GUILayout.Toolbar((int)Settings.VoiceMode, new[] { Text.HoldKey, Text.OpenMicrophone }), v => Settings.VoiceMode = (VoiceMode)v);
            if (Settings.VoiceMode == VoiceMode.HoldKey)
            {
                if (GUILayout.Button(_choosesKey ? Text.PressKey : string.Format(Text.Key, VoiceSystem.Key))) _choosesKey = !_choosesKey;
            }
            else
            {
                GUILayout.Label(string.Format(Text.Threshold, Settings.VoiceThreshold.ToString("0"), System.Decibels.ToString("0")), _text);
                Set(Settings.VoiceThreshold, GUILayout.HorizontalSlider(Settings.VoiceThreshold, LowestThreshold, HighestThreshold), v => Settings.VoiceThreshold = v);
                GUILayout.Label(Text.Headphones, _text);
            }

            if (Event.current.type == EventType.Layout && Time.realtimeSinceStartup > _looked + SecondsBetweenLooks)
            {
                _looked = Time.realtimeSinceStartup;
                _microphones = System.Microphone.Names;
            }

            var chosen = Settings.VoiceMicrophone;
            if (chosen != "" && !_microphones.Contains(chosen)) GUILayout.Label(string.Format(Text.NotPluggedIn, chosen), _text);
            else if (_microphones.Length == 0) GUILayout.Label(Text.NoMicrophone, _text);
            else if (System.Problem == MicrophoneProblem.Silent) GUILayout.Label(Text.SilentMicrophone, _text);
            if (chosen == "" && _microphones.Length == 0) return;

            GUILayout.BeginHorizontal();
            GUILayout.Label(Text.Microphone, GUILayout.ExpandWidth(false));
            if (GUILayout.Button(chosen != "" ? chosen : Text.PreferredMicrophone))
            {
                var next = Array.IndexOf(_microphones, chosen) + 1;
                Set(chosen, next < _microphones.Length ? _microphones[next] : "", v => Settings.VoiceMicrophone = v);
            }

            GUILayout.EndHorizontal();
        }

        private static void DrawPlayers()
        {
            GUILayout.Label(Text.Players);
            var nobody = true;
            foreach (var player in StatusSystem.Singleton.PlayerStatusList.Keys.OrderBy(p => p))
            {
                nobody = false;
                var volume = System.GetVolume(player);
                var muted = System.IsMuted(player);
                GUILayout.BeginHorizontal();
                var color = GUI.contentColor;
                if (System.WhoSpeaks.Contains(player)) GUI.contentColor = Color.green;
                GUILayout.Label(player, GUILayout.Width(120));
                GUI.contentColor = color;
                Set(volume, GUILayout.HorizontalSlider(volume, 0, LoudestVolume), v => System.SetVolume(player, v, muted));
                GUILayout.Label($"{volume * 100:0} %", GUILayout.Width(50));
                Set(muted, GUILayout.Toggle(muted, Text.Mute, ToggleButtonStyle, GUILayout.Width(70)), v => System.SetVolume(player, volume, v));
                GUILayout.EndHorizontal();
            }

            if (nobody) GUILayout.Label(Text.NobodyElse);
        }

        private static void Set<T>(T before, T now, Action<T> set)
        {
            if (before.Equals(now)) return;
            set(now);
            _unsaved = true;
        }

        /// <summary>
        /// Asks for every key, because Unity reports neither Ctrl nor the buttons at the side of a mouse as typed ones.
        /// </summary>
        private static void ChooseKey()
        {
            foreach (KeyCode key in Enum.GetValues(typeof(KeyCode)))
            {
                if (key >= KeyCode.Mouse0 && key <= KeyCode.Mouse2 || !Input.GetKeyDown(key)) continue;
                _choosesKey = false;
                if (key != KeyCode.Escape) Set(Settings.VoiceKey, key.ToString(), v => Settings.VoiceKey = v);
                return;
            }
        }

        /// <summary>
        /// In the space center a click must not go through the window. While the player chooses a key, it must do nothing else.
        /// </summary>
        public override void CheckWindowLock()
        {
            var mouse = Input.mousePosition;
            mouse.y = Screen.height - mouse.y;
            var needed = Display && MainSystem.NetworkState >= ClientState.Running &&
                         (_choosesKey || !HighLogic.LoadedSceneIsFlight && WindowRect.Contains(mouse));
            if (needed && !IsWindowLocked)
            {
                InputLockManager.SetControlLock(ControlTypes.ALLBUTCAMERAS, LockName);
                IsWindowLocked = true;
            }
            else if (!needed) RemoveWindowLock();
        }

        public override void RemoveWindowLock()
        {
            if (!IsWindowLocked) return;
            IsWindowLocked = false;
            InputLockManager.RemoveControlLock(LockName);
        }
    }
}
