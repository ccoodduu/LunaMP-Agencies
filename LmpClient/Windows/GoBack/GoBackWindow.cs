using LmpClient.Base;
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

        private static QuicksaveSystem System => QuicksaveSystem.Singleton;
        private static bool IsAsked => System.State?.State == GoBackState.Proposed && HighLogic.LoadedScene >= GameScenes.SPACECENTER;
        private static bool ClockStandsStill => SharedWarp.Enabled && WarpSystem.Singleton.SharedWarp.StandsStill;

        public override bool Display
        {
            get => IsAsked || System.Homecoming.UnderWay || ClockStandsStill;
            set { }
        }

        protected override void DrawGui()
        {
            GUI.skin = DefaultSkin;
            WindowRect = FixWindowPos(GUILayout.Window(6741 + MainSystem.WindowOffset, WindowRect, DrawContent, "Go back", LayoutOptions));
        }

        public override void SetStyles()
        {
            WindowRect = new Rect(Screen.width / 2f - WindowWidth / 2, 180, WindowWidth, WindowHeight);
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
            GUILayout.Label($"{(isMine ? "You want" : state.Proposer + " wants")} to go back {Ago(state.SecondsAgo)}, to {(state.Launch == 0 ? "the" : "before the")} {state.Point.Trim('(', ')')}. " +
                            "Everything since then is lost for everybody.");
            var others = state.Missing.Where(p => p != me).ToArray();
            if (others.Length > 0) GUILayout.Label("Waiting for " + string.Join(", ", others));
            GUILayout.BeginHorizontal();
            if (state.Missing.Contains(me))
            {
                if (GUILayout.Button(isMine ? "Go back" : "Accept")) System.Accept();
                if (GUILayout.Button(isMine ? "Cancel" : "Decline")) System.Decline();
            }
            else if (isMine && GUILayout.Button("Cancel"))
            {
                System.Decline();
            }
            GUILayout.EndHorizontal();
        }

        private static string Ago(double seconds) => seconds < 90 ? $"{Math.Round(seconds)} seconds" : $"{Math.Round(seconds / 60)} minutes";

        private static void DrawHomecoming()
        {
            GUILayout.Label($"Everybody goes back. {System.Homecoming.Status}...");
            if (GUILayout.Button("Stop this")) System.Homecoming.GiveUp();
        }

        private static void DrawWaiting()
        {
            var warp = WarpSystem.Singleton.SharedWarp;
            GUILayout.Label("The clock stands still until everybody is back. Waiting for " + string.Join(", ", warp.State.Missing));
            if (!warp.State.Missing.Contains(SettingsSystem.CurrentSettings.PlayerName) && GUILayout.Button("Go on without them")) warp.GoOn();
        }
    }
}
