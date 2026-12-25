using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.Logbook;
using LmpCommon.Enums;
using LmpCommon.Logbook;
using System;
using System.Linq;
using UnityEngine;

namespace LmpClient.Windows.Logbook
{
    /// <summary>
    /// One page has the goals of the agency on top and the mission log below, the other one the missions to begin with. What a click changes is only shown when
    /// the server says so.
    /// </summary>
    public class LogbookWindow : Window<LogbookWindow>
    {
        private const float WindowWidth = 420;
        private const float WindowHeight = 480;
        private const float LogHeight = 170;
        private const string LockName = "LMP_LogbookLock";
        private const string TextField = "LMP_Goal";

        private static GUIStyle _doneStyle, _headStyle;
        private static Vector2 _goalsScroll, _logScroll;
        private static string _newGoal = string.Empty;
        private static string _changedText = string.Empty;
        private static Guid _changing;
        private static bool _typing;
        private static bool _showsMissions;

        private static bool _display;

        private static LogbookSystem Logbook => LogbookSystem.Singleton;
        private static LogbookWindowText Text => LocalizationContainer.LogbookWindowText;

        public override bool Display
        {
            get => base.Display && _display && MainSystem.NetworkState >= ClientState.Running && HighLogic.LoadedScene >= GameScenes.SPACECENTER;
            set => base.Display = _display = value;
        }

        protected override bool Resizable => true;

        public override void SetStyles()
        {
            WindowRect = new Rect(Screen.width / 2f - WindowWidth / 2, Screen.height / 2f - WindowHeight / 2, WindowWidth, WindowHeight);
            MoveRect = new Rect(0, 0, int.MaxValue, TitleHeight);
            _doneStyle = new GUIStyle(Skin.label) { normal = { textColor = XKCDColors.KSPNeutralUIGrey } };
            _headStyle = new GUIStyle(Skin.label) { fontStyle = FontStyle.Bold };
            MissionsPage.SetStyles(Skin);
        }

        protected override void DrawGui()
        {
            WindowRect = FixWindowPos(GUILayout.Window(6743 + MainSystem.WindowOffset, WindowRect, DrawContent, Text.Title,
                GUILayout.MinWidth(WindowWidth), GUILayout.MinHeight(WindowHeight)));
        }

        protected override void DrawWindowContent(int windowId)
        {
            GUILayout.BeginVertical();
            GUI.DragWindow(MoveRect);
            DrawPages();
            if (_showsMissions)
            {
                MissionsPage.Draw();
            }
            else
            {
                DrawNewGoal();
                DrawGoals();
                DrawLog();
            }

            GUILayout.EndVertical();
            _typing = GUI.GetNameOfFocusedControl().StartsWith(TextField);
        }

        private static void DrawPages()
        {
            var missions = LocalizationContainer.FirstMissionText;
            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(!_showsMissions, missions.Goals, Skin.button)) _showsMissions = false;
            if (GUILayout.Toggle(_showsMissions, missions.Page, Skin.button)) _showsMissions = true;
            GUILayout.EndHorizontal();
        }

        private static void DrawNewGoal()
        {
            GUILayout.BeginHorizontal();
            var enter = PressedEnterIn(TextField);
            GUI.SetNextControlName(TextField);
            _newGoal = GUILayout.TextField(_newGoal, GoalList.MaxLength);
            if ((GUILayout.Button(Text.Add, GUILayout.ExpandWidth(false)) || enter) && _newGoal.Trim().Length > 0)
            {
                Logbook.Add(_newGoal);
                _newGoal = string.Empty;
                GUI.FocusControl(null);
            }
            GUILayout.EndHorizontal();
        }

        private static void DrawGoals()
        {
            _goalsScroll = GUILayout.BeginScrollView(_goalsScroll, GUILayout.ExpandHeight(true));
            if (Logbook.Goals.Length == 0) GUILayout.Label(Text.NoGoals, _doneStyle);
            foreach (var goal in Logbook.Goals.OrderBy(g => g.Done))
            {
                GUILayout.BeginHorizontal();
                if (goal.Id == _changing) DrawChange(goal);
                else DrawGoal(goal);
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
        }

        private static void DrawGoal(Goal goal)
        {
            if (GUILayout.Toggle(goal.Done, string.Empty, GUILayout.ExpandWidth(false)) != goal.Done) Logbook.Tick(goal, !goal.Done);
            GUILayout.Label(goal.Done ? $"{goal.Text} ({goal.DoneBy}, {KSPUtil.PrintDateCompact(goal.DoneTime, false)})" : goal.Text,
                goal.Done ? _doneStyle : Skin.label, GUILayout.ExpandWidth(true));
            if (GUILayout.Button(Text.Change, GUILayout.ExpandWidth(false)))
            {
                _changing = goal.Id;
                _changedText = goal.Text;
            }
            if (GUILayout.Button(Text.Delete, GUILayout.ExpandWidth(false))) Logbook.Delete(goal);
        }

        private static void DrawChange(Goal goal)
        {
            var enter = PressedEnterIn(TextField + "Change");
            GUI.SetNextControlName(TextField + "Change");
            _changedText = GUILayout.TextField(_changedText, GoalList.MaxLength);
            var save = GUILayout.Button(Text.Save, GUILayout.ExpandWidth(false));
            var cancel = GUILayout.Button(Text.Cancel, GUILayout.ExpandWidth(false));
            if (save || enter) Logbook.Edit(goal, _changedText);
            if (!save && !enter && !cancel) return;
            _changing = Guid.Empty;
            GUI.FocusControl(null);
        }

        private static void DrawLog()
        {
            GUILayout.Label(Text.Log, _headStyle);
            _logScroll = GUILayout.BeginScrollView(_logScroll, GUILayout.Height(LogHeight));
            if (Logbook.Log.Count == 0) GUILayout.Label(Text.NoLog, _doneStyle);
            foreach (var line in Logbook.Log) GUILayout.Label(line);
            GUILayout.EndScrollView();
        }

        private static bool PressedEnterIn(string field) =>
            Event.current.type == EventType.KeyDown && Event.current.character == '\n' && GUI.GetNameOfFocusedControl() == field;

        /// <summary>
        /// While somebody types, a letter must not steer the vessel. In the space center a click must not go through the window.
        /// </summary>
        public override void CheckWindowLock()
        {
            var mouse = Input.mousePosition;
            mouse.y = Screen.height - mouse.y;
            var overWindow = WindowRect.Contains(mouse);
            if (_typing && !overWindow && Event.current.type == EventType.MouseDown) GUI.FocusControl(null);
            WindowLock.Set(LockName, !Display ? ControlTypes.None : _typing ? WindowLock.Typing :
                !HighLogic.LoadedSceneIsFlight && overWindow ? WindowLock.Hovering : ControlTypes.None);
        }

        public override void RemoveWindowLock() => WindowLock.Set(LockName, ControlTypes.None);
    }
}
