using LmpClient.Base;
using LmpClient.Systems.Agency;
using LmpClient.Systems.Lock;
using LmpClient.Systems.PlayerColorSys;
using LmpClient.Utilities;
using LmpCommon.Enums;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Windows.MissionControl
{
    /// <summary>
    /// Follows a flight without being aboard: the flights on top, the chosen one below. See docs/design/mission-control.md
    /// </summary>
    public class MissionControlWindow : Window<MissionControlWindow>
    {
        private class Flight
        {
            public Guid Id;
            public string Name;
            public string Pilot;
            public string Details;
        }

        private const float WindowWidth = 480;
        private const float WindowHeight = 500;
        private const float StatusWindowWidth = 310;
        private const float ListHeight = 95;
        private const float NameWidth = 125;
        private const float ValueWidth = 120;
        private const float BarHeight = 10;
        private const float RowHeight = 24;
        private const float RowPadding = 6;
        private const float RowGap = 12;
        private const float RefreshInterval = 0.5f;
        private const string LockName = "LMP_MissionControlLock";

        private static readonly Color BarBackground = new Color(0, 0, 0, 0.5f);

        private static GUIStyle _nameStyle, _valueStyle, _titleStyle;
        private static readonly List<Flight> Flights = new List<Flight>();
        private static Vector2 _listScroll, _reportScroll;
        private static FlightReport _report;
        private static bool _alsoUnmanned;
        private static float _refreshAt;
        private static bool _display;

        /// <summary>
        /// The vessel whose data is shown
        /// </summary>
        public static Guid Chosen { get; set; }

        public override bool Display
        {
            get => base.Display && _display && MainSystem.NetworkState >= ClientState.Running && HighLogic.LoadedScene >= GameScenes.SPACECENTER;
            set => base.Display = _display = value;
        }

        protected override bool Resizable => true;

        public override void SetStyles()
        {
            WindowRect = new Rect(Screen.width * 0.9f - StatusWindowWidth - WindowWidth, Screen.height / 2f - WindowHeight / 2, WindowWidth, WindowHeight);
            MoveRect = new Rect(0, 0, int.MaxValue, TitleHeight);
            _nameStyle = new GUIStyle(Skin.label) { normal = { textColor = XKCDColors.KSPNeutralUIGrey }, wordWrap = false, richText = false };
            _valueStyle = new GUIStyle(Skin.label) { normal = { textColor = Color.white }, fontStyle = FontStyle.Bold, wordWrap = false, richText = false };
            _titleStyle = new GUIStyle(_valueStyle) { fontSize = 16 };
        }

        public override void Update()
        {
            base.Update();
            if (!Display || Time.realtimeSinceStartup < _refreshAt) return;

            _refreshAt = Time.realtimeSinceStartup + RefreshInterval;
            Flights.Clear();
            Flights.AddRange(FlightGlobals.Vessels.Where(IsFlight).Select(Describe).Where(f => _alsoUnmanned || f.Pilot != null)
                .OrderBy(f => f.Pilot == null).ThenBy(f => f.Pilot).ThenBy(f => f.Name));
            if (Flights.All(f => f.Id != Chosen)) Chosen = Flights.FirstOrDefault()?.Id ?? Guid.Empty;
            var vessel = Chosen == Guid.Empty ? null : FlightGlobals.FindVessel(Chosen);
            _report = vessel ? FlightReport.Of(vessel) : null;
        }

        protected override void DrawGui()
        {
            WindowRect = FixWindowPos(GUILayout.Window(6727 + MainSystem.WindowOffset, WindowRect, DrawContent, MissionControlTexts.Title,
                GUILayout.MinWidth(WindowWidth), GUILayout.MinHeight(WindowHeight)));
        }

        protected override void DrawWindowContent(int windowId)
        {
            GUILayout.BeginVertical();
            GUI.DragWindow(MoveRect);
            DrawFlights();
            if (_report != null)
            {
                _reportScroll = GUILayout.BeginScrollView(_reportScroll, GUILayout.ExpandHeight(true));
                DrawReport(_report);
                GUILayout.EndScrollView();
            }
            else
            {
                GUILayout.FlexibleSpace();
            }
            GUILayout.EndVertical();
        }

        private static bool IsFlight(Vessel vessel) => vessel && vessel.orbitDriver && vessel.protoVessel != null && vessel.vesselType > VesselType.Unknown &&
                                                       vessel.vesselType < VesselType.Flag && VisibilityClient.CanSee(vessel);

        private static Flight Describe(Vessel vessel)
        {
            var pilot = LockSystem.LockQuery.GetControlLockOwner(vessel.id);
            return new Flight
            {
                Id = vessel.id,
                Name = vessel.GetDisplayName(),
                Pilot = string.IsNullOrEmpty(pilot) ? null : pilot,
                Details = Vessel.GetSituationString(vessel),
            };
        }

        private static void DrawFlights()
        {
            _listScroll = GUILayout.BeginScrollView(_listScroll, GUILayout.Height(ListHeight));
            if (Flights.Count == 0) GUILayout.Label(MissionControlTexts.NoFlights, _nameStyle);
            foreach (var flight in Flights)
            {
                var row = GUILayoutUtility.GetRect(0, RowHeight, GUILayout.ExpandWidth(true));
                var choose = GUI.Toggle(row, flight.Id == Chosen, string.Empty, Skin.button) && flight.Id != Chosen;
                row.xMin += RowPadding;
                DrawInRow(ref row, flight.Name, Color.white);
                DrawInRow(ref row, flight.Pilot == null ? MissionControlTexts.NobodyFlies : MissionControlTexts.Pilot(flight.Pilot),
                    PlayerColorSystem.Singleton.GetPlayerTextColor(flight.Pilot));
                DrawInRow(ref row, flight.Details, Color.white);
                if (choose)
                {
                    Chosen = flight.Id;
                    _refreshAt = 0;
                }
            }
            GUILayout.EndScrollView();
            GUILayout.BeginHorizontal();
            _alsoUnmanned = GUILayout.Toggle(_alsoUnmanned, MissionControlTexts.AlsoUnmanned);
            GUILayout.FlexibleSpace();
            if (MapScreen.IsOpen && _report != null && GUILayout.Button(MissionControlTexts.ShowOnMap)) ShowOnMap();
            GUILayout.EndHorizontal();
        }

        /// <summary>
        /// Not one text with colors in it: the player writes the name of the vessel, and could write such colors as well.
        /// </summary>
        private static void DrawInRow(ref Rect row, string text, Color color)
        {
            var before = GUI.contentColor;
            GUI.contentColor = color;
            var size = _valueStyle.CalcSize(new GUIContent(text));
            GUI.Label(new Rect(row.x, row.center.y - size.y / 2, Mathf.Clamp(row.width, 0, size.x), size.y), text, _valueStyle);
            GUI.contentColor = before;
            row.xMin += size.x + RowGap;
        }

        private static void DrawReport(FlightReport report)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(report.Name, _titleStyle);
            GUILayout.FlexibleSpace();
            GUILayout.Label(report.Situation, _valueStyle);
            GUILayout.EndHorizontal();

            Row(MissionControlTexts.MissionTime, MissionControlTexts.Time(report.MissionTime), MissionControlTexts.Stage, report.Stage.ToString());
            if (report.AboveGround == null || report.IsOrbitalSpeed) Row(MissionControlTexts.Altitude, MissionControlTexts.Length(report.Altitude));
            else Row(MissionControlTexts.Altitude, MissionControlTexts.Length(report.Altitude), MissionControlTexts.AboveGround, MissionControlTexts.Length(report.AboveGround.Value));
            Row(report.IsOrbitalSpeed ? MissionControlTexts.OrbitalSpeed : MissionControlTexts.SurfaceSpeed, MissionControlTexts.Speed(report.Speed));
            Row(MissionControlTexts.Apoapsis, End(report.Apoapsis, report.TimeToApoapsis));
            Row(MissionControlTexts.Periapsis, End(report.Periapsis, report.TimeToPeriapsis));
            Row(MissionControlTexts.NextManeuver, report.NextManeuver == null ? MissionControlTexts.Unknown : MissionControlTexts.Speed(report.NextManeuver.Value.Size) + ", " +
                MissionControlTexts.In(report.NextManeuver.Value.Time - Planetarium.GetUniversalTime()));
            Row(MissionControlTexts.Crew, report.Crew.Count == 0 ? MissionControlTexts.NoCrew : string.Join(", ", report.Crew));

            if (report.Throttle == null) Row(MissionControlTexts.Throttle, MissionControlTexts.Unknown);
            else Bar(MissionControlTexts.Throttle, report.Throttle.Value, MissionControlTexts.Percent(report.Throttle.Value), XKCDColors.KSPBadassGreen);
            foreach (var resource in report.Resources)
                Bar(resource.Name, resource.Amount / resource.Capacity, MissionControlTexts.Amount(resource.Amount, resource.Capacity), XKCDColors.KSPUnnamedCyan);
        }

        private static string End(double? height, double seconds) =>
            height == null ? MissionControlTexts.Unknown : $"{MissionControlTexts.Length(height.Value)}, {MissionControlTexts.In(seconds)}";

        private static void Row(string name, string value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(name, _nameStyle, GUILayout.Width(NameWidth));
            GUILayout.Label(value, _valueStyle);
            GUILayout.EndHorizontal();
        }

        private static void Row(string name, string value, string secondName, string secondValue)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(name, _nameStyle, GUILayout.Width(NameWidth));
            GUILayout.Label(value, _valueStyle, GUILayout.Width(ValueWidth));
            GUILayout.Label(secondName, _nameStyle, GUILayout.Width(NameWidth));
            GUILayout.Label(secondValue, _valueStyle);
            GUILayout.EndHorizontal();
        }

        private static void Bar(string name, double fraction, string value, Color color)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(name, _nameStyle, GUILayout.Width(NameWidth));
            var line = GUILayoutUtility.GetRect(ValueWidth, BarHeight, GUILayout.ExpandWidth(true), GUILayout.Height(_nameStyle.lineHeight + _nameStyle.padding.vertical));
            var bar = new Rect(line.x, line.center.y - BarHeight / 2, line.width, BarHeight);
            Fill(bar, BarBackground);
            Fill(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01((float)fraction), bar.height), color);
            GUILayout.Label(value, _valueStyle, GUILayout.Width(ValueWidth));
            GUILayout.EndHorizontal();
        }

        private static void Fill(Rect rect, Color color)
        {
            var before = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = before;
        }

        private static void ShowOnMap()
        {
            var vessel = FlightGlobals.FindVessel(Chosen);
            if (vessel && vessel.mapObject) PlanetariumCamera.fetch.SetTarget(vessel.mapObject);
        }

        /// <summary>
        /// In the space center a click must not go through the window.
        /// </summary>
        public override void CheckWindowLock()
        {
            var mouse = Input.mousePosition;
            mouse.y = Screen.height - mouse.y;
            var needed = Display && !HighLogic.LoadedSceneIsFlight && WindowRect.Contains(mouse);
            if (needed && !IsWindowLocked)
            {
                InputLockManager.SetControlLock(ControlTypes.ALLBUTCAMERAS, LockName);
                IsWindowLocked = true;
            }
            else if (!needed)
            {
                RemoveWindowLock();
            }
        }

        public override void RemoveWindowLock()
        {
            if (!IsWindowLocked) return;
            IsWindowLocked = false;
            InputLockManager.RemoveControlLock(LockName);
        }
    }
}
