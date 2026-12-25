using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.Warp;
using LmpCommon.Time;
using System.Linq;
using UnityEngine;

namespace LmpClient.Windows.WarpTogether
{
    /// <summary>
    /// Only visible while somebody wants to warp or the players warp together
    /// </summary>
    public class WarpTogetherWindow : Window<WarpTogetherWindow>
    {
        private const float WindowWidth = 320;
        private const float WindowHeight = 90;

        private static WarpTogetherText Text => LocalizationContainer.WarpTogetherText;
        private static readonly AnswerKeys Keys = new AnswerKeys();
        private int _drawnState;
        private static bool IsAsked => Warp.State != null && Warp.State.State == SharedClockState.Proposed && Warp.State.Missing.Contains(SettingsSystem.CurrentSettings.PlayerName);
        private static SharedWarp Warp => WarpSystem.Singleton.SharedWarp;

        public override bool Display
        {
            get => SharedWarp.Enabled && HighLogic.LoadedScene >= GameScenes.SPACECENTER &&
                   Warp.State != null && Warp.State.State != SharedClockState.Idle;
            set { }
        }

        protected override void DrawGui()
        {
            WindowRect = FixWindowPos(GUILayout.Window(6740 + MainSystem.WindowOffset, WindowRect, DrawContent, Text.Title, LayoutOptions));
        }

        public override void Update()
        {
            base.Update();
            var state = Warp.State?.Id ?? 0;
            if (state != _drawnState) WindowRect.height = WindowHeight;
            _drawnState = state;
            var answer = Keys.Read(Display && IsAsked ? state.ToString() : null);
            if (answer == true) Warp.Accept();
            if (answer == false) Warp.Decline();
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
            var state = Warp.State;
            var me = SettingsSystem.CurrentSettings.PlayerName;
            GUILayout.BeginVertical();
            GUI.DragWindow(MoveRect);

            if (state.State == SharedClockState.Proposed)
            {
                GUILayout.Label(string.Format(Wish(state, state.Proposer == me), state.Proposer, state.ProposedRate,
                    state.Target > 0 ? KSPUtil.PrintTime(state.Target - Planetarium.GetUniversalTime(), 2, false) : string.Empty));
                var others = state.Missing.Where(p => p != me).ToArray();
                if (others.Length > 0) GUILayout.Label(string.Format(Text.WaitingFor, string.Join(", ", others)));
                GUILayout.BeginHorizontal();
                if (state.Missing.Contains(me))
                {
                    if (GUILayout.Button(Keys.WithYes(Text.Accept))) Warp.Accept();
                    if (GUILayout.Button(Keys.WithNo(Text.Decline))) Warp.Decline();
                }
                else if (state.Proposer == me && GUILayout.Button(Text.Cancel))
                {
                    Warp.Stop();
                }
                GUILayout.EndHorizontal();
            }
            else if (state.State == SharedClockState.Warping)
            {
                GUILayout.Label($"{string.Format(state.Physics ? Text.TimeRuns : Text.Warping, Warp.Rate)} {string.Format(state.Slowest == me ? Text.YouSetRate : Text.SetsRate, state.Slowest)}");
                if (state.Segment.Rate <= 1)
                    GUILayout.Label(state.Physics ? Text.CannotSimulate : Text.CannotWarp);
                if (GUILayout.Button(Text.Stop)) Warp.Stop();
            }

            GUILayout.EndVertical();
        }

        private static string Wish(SharedClockInfo state, bool isMine)
        {
            if (state.Physics) return isMine ? Text.YouWantFasterTime : Text.WantsFasterTime;
            if (state.Target > 0) return isMine ? Text.YouWantFor : Text.WantsFor;
            return isMine ? Text.YouWant : Text.Wants;
        }
    }
}
