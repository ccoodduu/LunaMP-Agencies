using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.Report;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Enums;
using LmpCommon.Report;
using UnityEngine;

namespace LmpClient.Windows.Report
{
    /// <summary>
    /// Asks what went wrong, shows how the report comes together and where it is. Also in the main menu and after a crash.
    /// </summary>
    public class ReportWindow : Window<ReportWindow>
    {
        private const float WindowWidth = 420, WindowHeight = 150, TextHeight = 70;
        private const string LockName = "LMP_ReportLock";

        private static GUIStyle _smallStyle;

        private static ReportText Text => LocalizationContainer.ReportText;
        private static ReportSystem Reports => ReportSystem.Singleton;

        /// <summary>
        /// What the player wrote. It stays when the window is closed or the server refuses.
        /// </summary>
        public static string Typed { get; set; } = "";

        public override void SetStyles()
        {
            // The window to connect and the status window are on the right.
            WindowRect = new Rect(50, Screen.height / 2f - WindowHeight, WindowWidth, WindowHeight);
            MoveRect = new Rect(0, 0, int.MaxValue, TitleHeight);
            _smallStyle = new GUIStyle(Skin.label) { fontSize = 12, normal = { textColor = XKCDColors.KSPNeutralUIGrey }, wordWrap = true, richText = false };
        }

        protected override void DrawGui()
        {
            // Each step needs another height.
            if (Event.current.type == EventType.Layout) WindowRect.height = WindowHeight;
            WindowRect = FixWindowPos(GUILayout.Window(6744 + MainSystem.WindowOffset, WindowRect, DrawContent, Text.Title, GUILayout.Width(WindowWidth), GUILayout.MinHeight(WindowHeight)));
        }

        protected override void DrawWindowContent(int windowId)
        {
            GUILayout.BeginVertical();
            GUI.DragWindow(MoveRect);
            switch (Reports.Step)
            {
                case ReportStep.Asking: DrawQuestion(); break;
                case ReportStep.AfterCrash: DrawOffer(); break;
                case ReportStep.Collecting: DrawProgress(); break;
                default: DrawResult(); break;
            }

            GUILayout.EndVertical();
        }

        private static void DrawText(string question)
        {
            GUILayout.Label(question);
            Typed = TextInput.Area(Typed, GUILayout.Height(TextHeight));
            if (Typed.Length > ReportRules.TextLength) Typed = Typed.Substring(0, ReportRules.TextLength);
            GUILayout.Label(Text.WhatIsInIt, _smallStyle);
        }

        private static void DrawQuestion()
        {
            DrawText(Text.WhatHappened);
            if (MainSystem.NetworkState < ClientState.Handshaked) GUILayout.Label(Text.NotConnected, _smallStyle);
            if (Reports.Notice != "") GUILayout.Label(Reports.Notice, BoldRedLabelStyle);
            if (GUILayout.Button(Text.Make)) Reports.Make(Typed);
        }

        private void DrawOffer()
        {
            DrawText(Text.AfterCrash);
            if (GUILayout.Button(Text.MakeWhenBack))
            {
                Reports.WhenBack(Typed);
                LunaScreenMsg.PostScreenMessage(Text.WillBeMade, 10, ScreenMessageStyle.UPPER_CENTER);
                Display = false;
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Text.MakeNow)) Reports.Make(Typed);
            if (GUILayout.Button(Text.No)) Display = false;
            GUILayout.EndHorizontal();
        }

        private static void DrawProgress()
        {
            GUILayout.Label(Text.BeingMade);
            foreach (var part in Reports.Progress)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(part.Key == ReportInbox.Server ? Text.Server : part.Key);
                GUILayout.FlexibleSpace();
                GUILayout.Label(part.Value >= 1 ? Text.Arrived : $"{part.Value * 100:0} %");
                GUILayout.EndHorizontal();
            }
        }

        private void DrawResult()
        {
            if (Reports.Step == ReportStep.Failed)
            {
                GUILayout.Label(Reports.Notice, BoldRedLabelStyle);
            }
            else
            {
                GUILayout.Label(Text.Ready);
                TextInput.Area(Reports.File, GUILayout.MaxWidth(WindowWidth));
                if (Reports.StaysOnServer) GUILayout.Label(string.IsNullOrEmpty(Reports.FileOnServer) ? Text.NotOnServer : string.Format(Text.StaysOnServer, Reports.FileOnServer));
                foreach (var missing in Reports.Missing) GUILayout.Label(missing, _smallStyle);
                GUILayout.Label(Text.StaysInFolder, _smallStyle);
                if (GUILayout.Button(Text.OpenFolder)) ReportSystem.OpenFolder(Reports.File);
            }

            if (GUILayout.Button(Text.Close)) Display = false;
        }

        /// <summary>
        /// The choice whether to take part in the reports of others
        /// </summary>
        public static void DrawOptions()
        {
            var settings = SettingsSystem.CurrentSettings;
            if (GUILayout.Button(Text.Button)) Reports.Open();
            var share = GUILayout.Toggle(settings.ShareReports, Text.Share);
            var withoutChat = GUILayout.Toggle(settings.ReportsWithoutChat, Text.WithoutChat);
            if (share == settings.ShareReports && withoutChat == settings.ReportsWithoutChat) return;

            settings.ShareReports = share;
            settings.ReportsWithoutChat = withoutChat;
            SettingsSystem.SaveSettings();
        }

        /// <summary>
        /// Outside of a flight a click must not go through the window. <see cref="TextInput"/> looks after the keys.
        /// </summary>
        public override void CheckWindowLock()
        {
            var overWindow = Display && WindowRect.Contains(new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y));
            WindowLock.Set(LockName, !HighLogic.LoadedSceneIsFlight && overWindow ? WindowLock.Hovering : ControlTypes.None);
        }

        public override void RemoveWindowLock() => WindowLock.Set(LockName, ControlTypes.None);
    }
}
