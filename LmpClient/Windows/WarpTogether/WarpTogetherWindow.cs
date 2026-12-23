using LmpClient.Base;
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

        private static SharedWarp Warp => WarpSystem.Singleton.SharedWarp;

        public override bool Display
        {
            get => SharedWarp.Enabled && HighLogic.LoadedScene >= GameScenes.SPACECENTER &&
                   Warp.State != null && Warp.State.State != SharedClockState.Idle;
            set { }
        }

        protected override void DrawGui()
        {
            GUI.skin = DefaultSkin;
            WindowRect = FixWindowPos(GUILayout.Window(6740 + MainSystem.WindowOffset, WindowRect, DrawContent, "Warp together", LayoutOptions));
        }

        public override void SetStyles()
        {
            WindowRect = new Rect(Screen.width / 2f - WindowWidth / 2, 80, WindowWidth, WindowHeight);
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
                var target = state.Target > 0 ? $" for {KSPUtil.PrintTime(state.Target - Planetarium.GetUniversalTime(), 2, false)}" : string.Empty;
                GUILayout.Label($"{(state.Proposer == me ? "You want" : state.Proposer + " wants")} {(state.Physics ? "time to run" : "to warp at")} {state.ProposedRate:0}x{(state.Physics ? " as fast for everybody. Flying goes on" : target)}");
                GUILayout.Label("Waiting for " + string.Join(", ", state.Missing));
                GUILayout.BeginHorizontal();
                if (state.Missing.Contains(me))
                {
                    if (GUILayout.Button("Accept")) Warp.Accept();
                    if (GUILayout.Button("Decline")) Warp.Decline();
                }
                else if (state.Proposer == me && GUILayout.Button("Cancel"))
                {
                    Warp.Stop();
                }
                GUILayout.EndHorizontal();
            }
            else if (state.State == SharedClockState.Warping)
            {
                GUILayout.Label($"{(state.Physics ? "Time runs" : "Everybody warps at")} {Warp.Rate:0}x{(state.Physics ? " as fast" : "")}. {(state.Slowest == me ? "You set" : state.Slowest + " sets")} the rate.");
                if (state.Segment.Rate <= 1)
                    GUILayout.Label(state.Physics ? "That computer cannot simulate faster." : "The warp goes on when this vessel can: no atmosphere, engine off, no ladder.");
                if (GUILayout.Button("Stop for all")) Warp.Stop();
            }

            GUILayout.EndVertical();
        }
    }
}
