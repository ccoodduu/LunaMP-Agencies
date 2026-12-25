using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.Logbook;
using LmpCommon.Missions;
using UnityEngine;

namespace LmpClient.Windows.Logbook
{
    /// <summary>
    /// The missions to begin with. One is open and says what to do, at first the next one that is not finished.
    /// </summary>
    internal static class MissionsPage
    {
        private static GUIStyle _titleStyle, _doneTitleStyle, _doneStyle, _howStyle, _missingStyle, _boxTitleStyle, _boxStyle;
        private static Vector2 _scroll;

        /// <summary>
        /// What the player opened by hand, or the one whose title was clicked to close it
        /// </summary>
        private static MissionId? _open;
        private static bool _hasChosen;

        private static FirstMissions Missions => LogbookSystem.Singleton.Missions;
        private static FirstMissionText Text => LocalizationContainer.FirstMissionText;

        public static void SetStyles(GUISkin skin)
        {
            _titleStyle = new GUIStyle(skin.button) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold };
            _doneTitleStyle = new GUIStyle(_titleStyle) { fontStyle = FontStyle.Normal, normal = { textColor = XKCDColors.KSPNeutralUIGrey } };
            _doneStyle = new GUIStyle(skin.label) { normal = { textColor = XKCDColors.KSPNeutralUIGrey } };
            _howStyle = new GUIStyle(skin.label) { wordWrap = true, padding = new RectOffset(24, 4, 0, 6) };
            _boxTitleStyle = new GUIStyle(skin.label) { fontStyle = FontStyle.Bold };
            _boxStyle = new GUIStyle(skin.label) { wordWrap = true };
            _missingStyle = new GUIStyle(skin.label) { wordWrap = true, normal = { textColor = XKCDColors.KSPNotSoGoodOrange } };
        }

        public static void Draw()
        {
            var open = _hasChosen ? _open : Missions.Next?.Id;
            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.ExpandHeight(true));
            foreach (var mission in FirstMission.All)
            {
                var done = Missions.Done(mission);
                var steps = FirstMissions.Steps(mission);
                if (GUILayout.Button($"{Text.Of(mission.Id)}  ({string.Format(Text.Progress, done, steps)})", done == steps ? _doneTitleStyle : _titleStyle))
                    Open(open == mission.Id ? (MissionId?)null : mission.Id);
                if (open == mission.Id) Draw(mission);
            }
            GUILayout.EndScrollView();
        }

        internal static void Open(MissionId? mission)
        {
            _hasChosen = true;
            _open = mission;
        }

        private static void Draw(FirstMission mission)
        {
            GUILayout.Label(Text.WhatFor(mission.Id));
            GUILayout.Label(Text.WhoDoes(mission.Id));
            if (mission.ReadyShip != null)
            {
                DrawFlying();
                DrawShip(mission.ReadyShip);
            }
            for (var i = 0; i < FirstMissions.Steps(mission); i++) DrawStep(mission, i);
            GUILayout.Space(8);
        }

        private static void DrawStep(FirstMission mission, int step)
        {
            var done = Missions.Find(mission, step);
            var name = Text.Of(mission.Steps[step]);
            if (done == null && Missions.Science(mission) is string science && mission.Steps[step].Deed == Deed.Science) name += $": {science}";
            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(done != null, string.Empty, GUILayout.ExpandWidth(false)) != (done != null)) Missions.Set(mission, step, done == null);
            GUILayout.Label(done == null ? name : string.Format(Text.DoneBy, name, done.Players, KSPUtil.PrintDateCompact(done.Time, false)), done == null ? GUI.skin.label : _doneStyle,
                GUILayout.ExpandWidth(true));
            GUILayout.EndHorizontal();
            if (done == null) GUILayout.Label(FirstMissions.How(mission, step), _howStyle);
        }

        /// <summary>
        /// The keys that every flight needs, in one place
        /// </summary>
        private static void DrawFlying()
        {
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(Text.HowToFly, _boxTitleStyle);
            GUILayout.Label(MissionKeys.Fill(Text.HowToFlyText), _boxStyle);
            GUILayout.EndVertical();
        }

        private static void DrawShip(string ship)
        {
            GUILayout.Label($"{ship}: {Text.About(ship)}");
            if (ReadyShips.Missing(ship) is string missing) GUILayout.Label(missing, _missingStyle);
            if (!ReadyShips.CanTake) GUILayout.Label(Text.OnlyAtHome, _doneStyle);
            else if (GUILayout.Button(new GUIContent(Text.TakeShip, Text.TakeShipTooltip))) ReadyShips.Take(ship);
        }
    }
}
