using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.Quicksave;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.Warp;
using LmpCommon.Quicksave;
using System;
using System.Linq;
using UnityEngine;

namespace LmpClient.Windows.GoBack
{
    /// <summary>
    /// Only visible while somebody wants to go back to a quicksave, or while this game or another one is on its way there
    /// </summary>
    public class GoBackWindow : Window<GoBackWindow>
    {
        private const float WindowWidth = 320;
        private const float WindowHeight = 90;

        private static GoBackText Text => LocalizationContainer.GoBackText;
        private static QuicksaveSystem System => QuicksaveSystem.Singleton;
        private static bool IsAsked => System.State?.State == GoBackState.Proposed && HighLogic.LoadedScene >= GameScenes.SPACECENTER;
        private static bool IsMissing => IsAsked && System.State.Missing.Contains(SettingsSystem.CurrentSettings.PlayerName);
        private static readonly AnswerKeys Keys = new AnswerKeys();
        private static bool ClockStandsStill => SharedWarp.Enabled && WarpSystem.Singleton.SharedWarp.StandsStill;

        public override bool Display
        {
            get => IsAsked || System.Homecoming.UnderWay || ClockStandsStill;
            set { }
        }

        protected override void DrawGui()
        {
            WindowRect = FixWindowPos(GUILayout.Window(6741 + MainSystem.WindowOffset, WindowRect, DrawContent, Text.Title, LayoutOptions));
        }

        public override void Update()
        {
            base.Update();
            var answer = Keys.Read(IsMissing && !System.Homecoming.UnderWay ? System.State.Id.ToString() : null);
            if (answer == true) System.Accept();
            if (answer == false) System.Decline();
        }

        public override void SetStyles()
        {
            WindowRect = PlaceOfQuestion(WindowWidth, WindowHeight);
            MoveRect = new Rect(0, 0, int.MaxValue, TitleHeight);
            LayoutOptions = new[]
            {
                GUILayout.MinWidth(WindowWidth), GUILayout.MaxWidth(WindowWidth), GUILayout.MinHeight(WindowHeight)
            };
        }

        protected override void DrawWindowContent(int windowId)
        {
            GUILayout.BeginVertical();
            GUI.DragWindow(MoveRect);
            if (System.Homecoming.UnderWay) DrawHomecoming();
            else if (IsAsked) DrawQuestion(System.State);
            else DrawWaiting();
            GUILayout.EndVertical();
        }

        private static void DrawQuestion(GoBackInfo state)
        {
            var me = SettingsSystem.CurrentSettings.PlayerName;
            var isMine = state.Proposer == me;
            GUILayout.Label(string.Format(Question(state, isMine), state.Proposer, Ago(state.SecondsAgo), state.Point.Trim('(', ')')));
            var others = state.Missing.Where(p => p != me).ToArray();
            if (others.Length > 0) GUILayout.Label(string.Format(Text.WaitingFor, string.Join(", ", others)));
            GUILayout.BeginHorizontal();
            if (IsMissing)
            {
                if (GUILayout.Button(Keys.WithYes(isMine ? Text.GoBack : Text.Accept))) System.Accept();
                if (GUILayout.Button(Keys.WithNo(isMine ? Text.Cancel : Text.Decline))) System.Decline();
            }
            else if (isMine && GUILayout.Button(Text.Cancel))
            {
                System.Decline();
            }
            GUILayout.EndHorizontal();
        }

        private static string Question(GoBackInfo state, bool isMine)
        {
            if (state.Launch != 0) return isMine ? Text.YouWantRevert : Text.WantsRevertTo;
            return isMine ? Text.YouWant : Text.Wants;
        }

        private static string Ago(double seconds) => seconds < 90 ? string.Format(Text.Seconds, Math.Round(seconds)) : string.Format(Text.Minutes, Math.Round(seconds / 60));

        private static void DrawHomecoming()
        {
            GUILayout.Label(string.Format(Text.EverybodyGoesBack, System.Homecoming.Status));
            if (GUILayout.Button(Text.GiveUp)) System.Homecoming.GiveUp();
        }

        private static void DrawWaiting()
        {
            var warp = WarpSystem.Singleton.SharedWarp;
            GUILayout.Label(string.Format(Text.ClockStandsStill, string.Join(", ", warp.State.Missing)));
            if (!warp.State.Missing.Contains(SettingsSystem.CurrentSettings.PlayerName) && GUILayout.Button(Text.GoOn)) warp.GoOn();
        }
    }
}
