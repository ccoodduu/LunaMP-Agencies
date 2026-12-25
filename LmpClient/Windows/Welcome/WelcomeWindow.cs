using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.Agency;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.Voice;
using LmpCommon.Enums;
using System.Linq;
using UnityEngine;

namespace LmpClient.Windows.Welcome
{
    /// <summary>
    /// The few things that a new player needs. It opens by itself at the first join of this installation, and later with a button.
    /// </summary>
    public class WelcomeWindow : Window<WelcomeWindow>
    {
        private const float WindowWidth = 460;
        private const float WindowHeight = 380;

        private static GUIStyle _text;

        private static WelcomeText Text => LocalizationContainer.WelcomeText;

        public override void SetStyles()
        {
            WindowRect = new Rect((Screen.width - WindowWidth) / 2 - 100, (Screen.height - WindowHeight) / 2, WindowWidth, WindowHeight);
            MoveRect = new Rect(0, 0, int.MaxValue, TitleHeight);
            _text = new GUIStyle(Skin.label) { wordWrap = true, normal = { textColor = Color.white }, margin = new RectOffset(4, 4, 4, 8) };
        }

        public override void Update()
        {
            base.Update();
            if (SettingsSystem.CurrentSettings.WelcomeShown || MainSystem.NetworkState < ClientState.Running || HighLogic.LoadedScene != GameScenes.SPACECENTER) return;
            SettingsSystem.CurrentSettings.WelcomeShown = true;
            SettingsSystem.SaveSettings();
            Display = true;
        }

        protected override void NetworkEventHandler(ClientState data)
        {
            if (data <= ClientState.Disconnected) Display = false;
        }

        protected override void DrawGui() =>
            WindowRect = FixWindowPos(GUILayout.Window(6745 + MainSystem.WindowOffset, WindowRect, DrawContent, Text.Title, GUILayout.Width(WindowWidth)));

        protected override void DrawWindowContent(int windowId)
        {
            GUILayout.BeginVertical();
            GUI.DragWindow(MoveRect);
            DrawGroup();
            GUILayout.Label(Text.Who, _text);
            GUILayout.Label(string.Format(Text.Walk, GameSettings.EVA_Use.name), _text);
            GUILayout.Label(Text.Build, _text);
            GUILayout.Label(string.Format(Text.Warp, GameSettings.TIME_WARP_INCREASE.name, GameSettings.TIME_WARP_DECREASE.name), _text);
            GUILayout.Label(string.Format(Text.Answer, AnswerKeys.Yes, AnswerKeys.No), _text);
            GUILayout.Label(string.Format(Text.Save, GameSettings.QUICKSAVE.name, GameSettings.QUICKLOAD.name), _text);
            GUILayout.Label(string.Format(Text.Talk, VoiceSystem.Key), _text);
            GUILayout.Label(Text.Again, _text);
            if (GUILayout.Button(Text.Start)) Display = false;
            GUILayout.EndVertical();
        }

        private static void DrawGroup()
        {
            var agency = AgencySystem.Singleton.GetMyAgency();
            if (agency == null) return;
            var others = agency.MemberDisplayNames.Where(m => m != SettingsSystem.CurrentSettings.PlayerName).ToArray();
            GUILayout.Label(others.Length == 0 ? string.Format(Text.Shared, agency.Name) : string.Format(Text.TogetherWith, string.Join(", ", others), agency.Name), _text);
        }
    }
}
