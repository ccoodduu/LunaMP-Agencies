using LmpClient.Base;
using LmpClient.Systems.Agency;
using LmpClient.Systems.Markers;
using LmpClient.Systems.PlayerColorSys;
using LmpClient.Systems.SettingsSys;
using LmpClient.Utilities;
using LmpCommon.Enums;
using LmpCommon.Markers;
using System;
using UnityEngine;

namespace LmpClient.Windows.Markers
{
    /// <summary>
    /// Sets, lists, changes and removes the common markers. What a click changes is only shown when the server says so.
    /// </summary>
    public class MarkersWindow : Window<MarkersWindow>
    {
        private const float WindowWidth = 440;
        private const float WindowHeight = 420;
        private const float DragPixels = 5;
        private const string LockName = "LMP_MarkersLock";
        private const string TextField = "LMP_Marker";

        private static GUIStyle _smallStyle, _textStyle;
        private static Vector2 _scroll;
        private static string _newText = string.Empty;
        private static bool? _onlyAgencyChoice;
        private static Guid _changing;
        private static string _changedText = string.Empty;
        private static bool _changedOnlyAgency;
        private static bool _picking;
        private static Vector3 _pressedAt;
        private static bool _typing;
        private static bool _display;

        private static MarkerSystem Markers => MarkerSystem.Singleton;
        private static bool SeveralAgencies => AgencySystem.Singleton.KnownAgencies.Count > 1;
        private static bool HasText => _newText.Trim().Length > 0;

        /// <summary>
        /// Where craft are hidden from rivals, a marker should not tell them where to look unless the player wants that. Also when there are no
        /// rivals yet: they would find the marker when they come.
        /// </summary>
        private static bool OnlyAgency => _onlyAgencyChoice ?? SettingsSystem.ServerSettings.AgencyHideCraft;

        private static bool AgenciesMatter => SeveralAgencies || SettingsSystem.ServerSettings.AgencyHideCraft;

        public override bool Display
        {
            get => base.Display && _display && MainSystem.NetworkState >= ClientState.Running && HighLogic.LoadedScene >= GameScenes.SPACECENTER;
            set => base.Display = _display = value;
        }

        protected override bool Resizable => true;

        public override void SetStyles()
        {
            WindowRect = new Rect(50, Screen.height / 2f - WindowHeight / 2, WindowWidth, WindowHeight);
            MoveRect = new Rect(0, 0, int.MaxValue, TitleHeight);
            _textStyle = new GUIStyle(Skin.label) { normal = { textColor = Color.white }, fontStyle = FontStyle.Bold, richText = false };
            _smallStyle = new GUIStyle(Skin.label) { fontSize = 12, normal = { textColor = XKCDColors.KSPNeutralUIGrey }, wordWrap = true, richText = false };
        }

        protected override void DrawGui()
        {
            WindowRect = FixWindowPos(GUILayout.Window(6726 + MainSystem.WindowOffset, WindowRect, DrawContent, MarkersTexts.Title,
                GUILayout.MinWidth(WindowWidth), GUILayout.MinHeight(WindowHeight)));
        }

        /// <summary>
        /// The next server may have other rules.
        /// </summary>
        protected override void NetworkEventHandler(ClientState state)
        {
            if (state <= ClientState.Disconnected) _onlyAgencyChoice = null;
        }

        public override void OnHide()
        {
            base.OnHide();
            _picking = false;
        }

        public override void Update()
        {
            base.Update();
            if (!_picking) return;
            if (!Display || !MapScreen.IsOpen || !HasText) _picking = false;
            else if (Input.GetMouseButtonDown(0)) _pressedAt = Input.mousePosition;
            else if (Input.GetMouseButtonUp(0) && !IsMouseOver && (Input.mousePosition - _pressedAt).magnitude < DragPixels) Pick(Input.mousePosition);
        }

        protected override void DrawWindowContent(int windowId)
        {
            GUILayout.BeginVertical();
            GUI.DragWindow(MoveRect);
            DrawNew();
            DrawList();
            MarkerSystem.Shown = GUILayout.Toggle(MarkerSystem.Shown, MarkersTexts.Show);
            GUILayout.EndVertical();
            _typing = GUI.GetNameOfFocusedControl().StartsWith(TextField);
        }

        private static void DrawNew()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(MarkersTexts.NewMarker, GUILayout.ExpandWidth(false));
            GUI.SetNextControlName(TextField);
            _newText = GUILayout.TextField(_newText, MarkerList.MaxLength);
            GUILayout.EndHorizontal();
            if (AgenciesMatter)
            {
                var only = GUILayout.Toggle(OnlyAgency, MarkersTexts.OnlyAgency);
                if (only != OnlyAgency) _onlyAgencyChoice = only;
            }

            GUILayout.BeginHorizontal();
            if (_picking)
            {
                GUILayout.Label(MarkersTexts.ClickOnMap);
                if (GUILayout.Button(MarkersTexts.Cancel, GUILayout.ExpandWidth(false))) _picking = false;
            }
            else
            {
                GUI.enabled = HasText && MarkerSystem.CanMarkOwnPlace;
                if (GUILayout.Button(new GUIContent(MarkersTexts.OwnPlace, MarkersTexts.OwnPlaceTooltip)))
                {
                    Markers.MarkOwnPlace(_newText, OnlyAgency);
                    TextIsUsed();
                }
                GUI.enabled = HasText && MapScreen.IsOpen;
                if (GUILayout.Button(new GUIContent(MarkersTexts.OnMap, MapScreen.IsOpen ? string.Empty : MarkersTexts.OnMapTooltip))) _picking = true;
                GUI.enabled = true;
            }
            GUILayout.EndHorizontal();
        }

        private static void Pick(Vector3 mouse)
        {
            if (Markers.MarkOnMap(mouse, _newText, OnlyAgency))
            {
                _picking = false;
                TextIsUsed();
            }
            else
            {
                LunaScreenMsg.PostScreenMessage(MarkersTexts.NothingThere, 3f, ScreenMessageStyle.UPPER_CENTER);
            }
        }

        private static void TextIsUsed()
        {
            _newText = string.Empty;
            GUI.FocusControl(null);
        }

        private static void DrawList()
        {
            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.ExpandHeight(true));
            if (Markers.Markers.Length == 0) GUILayout.Label(MarkersTexts.None, _smallStyle);
            foreach (var marker in Markers.Markers)
            {
                GUILayout.BeginVertical(Skin.box);
                GUILayout.BeginHorizontal();
                if (marker.Id == _changing) DrawChange(marker);
                else DrawMarker(marker);
                GUILayout.EndHorizontal();
                GUILayout.Label(Details(marker), _smallStyle);
                GUILayout.EndVertical();
            }
            GUILayout.EndScrollView();
        }

        private static string Details(SharedMarker marker)
        {
            var body = MarkerPlace.BodyOf(marker);
            var details = $"{MarkersTexts.Place(marker, body ? body.bodyDisplayName.LocalizeRemoveGender() : marker.Body)}, {MarkersTexts.SetBy(marker)}";
            if (MarkerLabels.TryGetDistance(marker, out var distance)) details += $", {MarkersTexts.Distance(distance)}";
            return marker.AgencyId == Guid.Empty || !AgenciesMatter ? details : $"{details}. {MarkersTexts.OnlyAgency}.";
        }

        private static void DrawMarker(SharedMarker marker)
        {
            var before = GUI.contentColor;
            GUI.contentColor = PlayerColorSystem.Singleton.GetPlayerTextColor(marker.Player);
            GUILayout.Label(marker.Text, _textStyle, GUILayout.ExpandWidth(true));
            GUI.contentColor = before;

            if (HighLogic.LoadedSceneIsFlight && !marker.InSpace && FlightGlobals.ActiveVessel && FlightGlobals.ActiveVessel.mainBody.bodyName == marker.Body &&
                GUILayout.Button(new GUIContent(Markers.IsNavigating(marker) ? MarkersTexts.StopWay : MarkersTexts.ShowWay, MarkersTexts.ShowWayTooltip), GUILayout.ExpandWidth(false)))
                Markers.Navigate(marker);
            if (GUILayout.Button(MarkersTexts.Change, GUILayout.ExpandWidth(false)))
            {
                _changing = marker.Id;
                _changedText = marker.Text;
                _changedOnlyAgency = marker.AgencyId != Guid.Empty;
            }
            if (GUILayout.Button(MarkersTexts.Remove, GUILayout.ExpandWidth(false))) Markers.Remove(marker);
        }

        private static void DrawChange(SharedMarker marker)
        {
            GUILayout.BeginVertical();
            GUI.SetNextControlName(TextField + "Change");
            _changedText = GUILayout.TextField(_changedText, MarkerList.MaxLength);
            if (AgenciesMatter && marker.OwnerAgencyId == AgencySystem.Singleton.MyAgencyId)
                _changedOnlyAgency = GUILayout.Toggle(_changedOnlyAgency, MarkersTexts.OnlyAgency);
            GUILayout.EndVertical();
            var save = GUILayout.Button(MarkersTexts.Save, GUILayout.ExpandWidth(false));
            if (save && _changedText.Trim().Length > 0) Markers.Change(marker, _changedText, _changedOnlyAgency);
            if (!GUILayout.Button(MarkersTexts.Cancel, GUILayout.ExpandWidth(false)) && !save) return;
            _changing = Guid.Empty;
            GUI.FocusControl(null);
        }

        private bool IsMouseOver
        {
            get
            {
                var mouse = Input.mousePosition;
                mouse.y = Screen.height - mouse.y;
                return WindowRect.Contains(mouse);
            }
        }

        /// <summary>
        /// While somebody types, a letter must not steer the vessel. In the space center a click must not go through the window.
        /// </summary>
        public override void CheckWindowLock()
        {
            var overWindow = IsMouseOver;
            if (_typing && !overWindow && Event.current.type == EventType.MouseDown) GUI.FocusControl(null);
            WindowLock.Set(LockName, !Display ? ControlTypes.None : _typing ? WindowLock.Typing :
                !HighLogic.LoadedSceneIsFlight && overWindow ? WindowLock.Hovering : ControlTypes.None);
        }

        public override void RemoveWindowLock() => WindowLock.Set(LockName, ControlTypes.None);
    }
}
