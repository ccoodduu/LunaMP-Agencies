using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.Aboard;
using LmpCommon.Aboard;
using LmpClient.Systems.Agency;
using LmpClient.Systems.Chat;
using LmpClient.Systems.CraftLibrary;
using LmpClient.Systems.KscWalk;
using LmpClient.Systems.VesselEvaSys;
using LmpClient.Systems.PlayerColorSys;
using LmpClient.Systems.Report;
using LmpClient.Systems.Screenshot;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.SharedEditor;
using LmpClient.Systems.Status;
using LmpClient.Systems.Warp;
using LmpClient.Windows.Admin;
using LmpClient.Windows.Agency;
using LmpClient.Windows.Chat;
using LmpClient.Windows.CraftLibrary;
using LmpClient.Windows.Debug;
using LmpClient.Windows.Markers;
using LmpClient.Windows.MissionControl;
using LmpClient.Windows.Logbook;
using LmpClient.Windows.Options;
using LmpClient.Windows.Screenshots;
using LmpClient.Windows.Steam;
using LmpClient.Windows.Systems;
using LmpClient.Windows.Vessels;
using LmpClient.Windows.Voice;
using LmpCommon;
using LmpCommon.Ksc;
using System;
using System.Linq;
using UnityEngine;

namespace LmpClient.Windows.Status
{
    public partial class StatusWindow
    {
        private static readonly WarpSystem WarpSystem = WarpSystem.Singleton;
        private static StatusWindowText Text => LocalizationContainer.StatusWindowText;

        protected override void DrawWindowContent(int windowId)
        {
            GUILayout.BeginVertical();
            GUI.DragWindow(MoveRect);

            DrawTopButtons();
            DrawSubspaces();
            DrawSharedEditor();
            DrawBoarding();
#if DEBUG
            DrawDebugSection();
#endif
            DrawGestures();
            SteamDrawer.DrawInvitations();
            DrawPlanningButtons();
            DrawBottomButtons();
            if (GUILayout.Button(LocalizationContainer.ReportText.Button)) ReportSystem.Singleton.Open();
            GUILayout.EndVertical();
        }

        private static bool OnFoot => HighLogic.LoadedSceneIsFlight && FlightGlobals.ActiveVessel && FlightGlobals.ActiveVessel.isEVA;

        private static void DrawGestures()
        {
            if (!OnFoot) return;

            GUILayout.BeginHorizontal();
            GUI.enabled = Gestures.Available;
            foreach (var gesture in Gestures.All)
                if (GUILayout.Button(gesture.Key()))
                    Gestures.Play(gesture.Value);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        private static void DrawPlanningButtons()
        {
            GUILayout.BeginHorizontal();
            MarkersWindow.Singleton.Display = GUILayout.Toggle(MarkersWindow.Singleton.Display,
                new GUIContent(LocalizationContainer.MarkersWindowText.Button, LocalizationContainer.MarkersWindowText.ButtonTooltip), ToggleButtonStyle);
            MissionControlWindow.Singleton.Display = GUILayout.Toggle(MissionControlWindow.Singleton.Display,
                new GUIContent(LocalizationContainer.MissionControlWindowText.Button, LocalizationContainer.MissionControlWindowText.ButtonTooltip), ToggleButtonStyle);
            GUILayout.EndHorizontal();
        }

        private static void DrawSharedEditor()
        {
            if (!HighLogic.LoadedSceneIsEditor) return;
            var editor = SharedEditorSystem.Singleton;
            if (editor.IsBuilding)
            {
                GUILayout.Label(editor.Current == null ? Text.JoiningCraft : StatusTexts.GetBuilders(editor.Current));
                if (GUILayout.Button(Text.BuildAlone)) editor.Leave(false);
                return;
            }

            GUI.enabled = SharedEditorSystem.CanOpen;
            if (GUILayout.Button(Text.BuildTogether)) editor.Open();
            GUI.enabled = true;
            foreach (var craft in editor.Crafts)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(StatusTexts.GetBuilders(craft));
                GUILayout.FlexibleSpace();
                if (!SharedEditorSystem.IsInSameEditor(craft)) GUILayout.Label(craft.Sph ? Text.InSph : Text.InVab);
                else if (GUILayout.Button(Text.JoinCraft)) editor.Join(craft);
                GUILayout.EndHorizontal();
            }
        }

        private static void DrawBoarding()
        {
            var text = LocalizationContainer.FlyAlongText;
            var boarding = AboardSystem.Singleton.Boarding;
            if (HighLogic.LoadedSceneIsEditor || AboardSystem.Singleton.IsPilot)
            {
                GUI.enabled = boarding.CanInvite;
                if (GUILayout.Button(new GUIContent(text.Invite, text.InviteTooltip))) boarding.Invite();
                GUI.enabled = true;
            }
            else if (FlyAlong.IsPassenger && GUILayout.Button(new GUIContent(text.Leave, text.LeaveTooltip)))
            {
                AboardSystem.Singleton.FlyAlong.Leave();
            }
        }

        private static void DrawFlyAlongButton(string playerName)
        {
            var text = LocalizationContainer.FlyAlongText;
            var flyAlong = AboardSystem.Singleton.FlyAlong;
            if (flyAlong.With == playerName)
            {
                if (GUILayout.Button(text.Cancel)) flyAlong.Cancel();
            }
            else if (flyAlong.With == null && flyAlong.Flights.ContainsKey(playerName) && GUILayout.Button(new GUIContent(text.Button, text.ButtonTooltip)))
            {
                flyAlong.Join(playerName);
            }
        }

        private static void DrawBottomButtons()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(DisconnectIcon))
                MainSystem.Singleton.DisconnectFromGame();
            OptionsWindow.Singleton.Display = GUILayout.Toggle(OptionsWindow.Singleton.Display, SettingsIcon, ToggleButtonStyle);
            LogbookWindow.Singleton.Display = GUILayout.Toggle(LogbookWindow.Singleton.Display, LocalizationContainer.LogbookWindowText.Button, ToggleButtonStyle);
            VoiceWindow.Singleton.Display = GUILayout.Toggle(VoiceWindow.Singleton.Display, LocalizationContainer.VoiceText.Button, ToggleButtonStyle);
            if (HighLogic.LoadedScene == GameScenes.SPACECENTER)
            {
                GUI.enabled = KscWalkSystem.Singleton.Available;
                if (GUILayout.Button(Text.Walk))
                    KscWalkSystem.Singleton.StartWalk();
                GUI.enabled = true;
            }
            if (OnFoot)
            {
                GUI.enabled = KscRover.Available;
                if (GUILayout.Button(Text.Rover))
                    KscRover.Bring();
                GUI.enabled = true;
            }
            GUILayout.EndHorizontal();
        }

        private void DrawTopButtons()
        {
            GUILayout.BeginHorizontal();

            ChatWindow.Singleton.Display = GUILayout.Toggle(ChatWindow.Singleton.Display,
                ChatSystem.Singleton.NewMessageReceived && Flash ? ChatRedIcon : ChatIcon, ToggleButtonStyle);
            CraftLibraryWindow.Singleton.Display = GUILayout.Toggle(CraftLibraryWindow.Singleton.Display,
                CraftLibrarySystem.Singleton.NewContent && Flash ? RocketRedIcon : RocketIcon, ToggleButtonStyle);
            ScreenshotsWindow.Singleton.Display = GUILayout.Toggle(ScreenshotsWindow.Singleton.Display,
                ScreenshotSystem.Singleton.NewContent && Flash ? CameraRedIcon : CameraIcon, ToggleButtonStyle);

            if (SettingsSystem.ServerSettings.AllowAdmin)
            {
                AdminWindow.Singleton.Display = GUILayout.Toggle(AdminWindow.Singleton.Display, AdminIcon, ToggleButtonStyle);
            }

            // Agencies window toggle — labeled rather than iconified to keep
            // the toolbar workable without adding new texture assets.
            AgencyWindow.Singleton.DisplayToggle = GUILayout.Toggle(
                AgencyWindow.Singleton.DisplayToggle,
                new GUIContent(Text.Agency, Text.AgencyTooltip),
                ToggleButtonStyle);

            GUILayout.EndHorizontal();
        }

        #region Subspace drawing 

        private static void DrawSubspaces()
        {
            _scrollPosition =
                GUILayout.BeginScrollView(_scrollPosition, _subspaceListStyle, GUILayout.ExpandHeight(true));

            for (var i = 0; i < SubspaceDisplay.Count; i++)
            {
                GUILayout.BeginVertical(_subspaceStyle, GUILayout.ExpandWidth(true));
                GUILayout.BeginHorizontal(GUILayout.ExpandWidth(true));
                if (SubspaceDisplay[i].SubspaceId == -1)
                {
                    GUILayout.Label(StatusTexts.GetTimeLabel(SubspaceDisplay[i]));
                    GUILayout.FlexibleSpace();
                    GUILayout.Label(StatusTexts.WarpingLabelTxt, BoldRedLabelStyle);
                }
                else
                {
                    GUILayout.Label(StatusTexts.GetTimeLabel(SubspaceDisplay[i]));
                    GUILayout.FlexibleSpace();
                    if (NotWarpingAndIsFutureSubspace(SubspaceDisplay[i].SubspaceId) && GUILayout.Button(SyncIcon))
                        WarpSystem.Singleton.SyncToSubspace(SubspaceDisplay[i].SubspaceId);
                }

                GUILayout.EndHorizontal();

                for (var j = 0; j < SubspaceDisplay[i].Players.Count; j++)
                {
                    DrawPlayerEntry(StatusSystem.Singleton.GetPlayerStatus(SubspaceDisplay[i].Players[j]));
                }

                GUILayout.EndVertical();
            }

            GUILayout.EndScrollView();

            //Our scroll list will capture the scrollwheel.
            if (Event.current.type == EventType.ScrollWheel) Event.current.Use();
        }

        private static bool NotWarpingAndIsFutureSubspace(int subspaceId)
        {
            return !WarpSystem.CurrentlyWarping && WarpSystem.CurrentSubspace != subspaceId &&
                   WarpSystem.Subspaces.ContainsKey(WarpSystem.CurrentSubspace) && WarpSystem.Subspaces.ContainsKey(subspaceId) &&
                   WarpSystem.Subspaces[WarpSystem.CurrentSubspace] < WarpSystem.Subspaces[subspaceId];
        }

        private static void DrawPlayerEntry(PlayerStatus playerStatus)
        {
            if (playerStatus == null)
                return;
            GUILayout.BeginHorizontal();

            AgencyStyle agencyStyle = null;
            var agency = Guid.Empty;
            var agenciesOn = SettingsSystem.CurrentSettings.AgencyChatPlayerList;
            if (agenciesOn)
            {
                agency = AgencyPresentation.GetPlayerAgency(playerStatus.PlayerName);
                if (agency != Guid.Empty && !AgencyPresentation.TryGetFrameAgencyStyle(agency, out agencyStyle))
                {
                    agency = Guid.Empty;
                    agencyStyle = null;
                }
            }

            var version = AgencyIdentityClient.Version;
            var useAgencyColour = agencyStyle != null && agencyStyle.FrameHasColour;
            var colourAgency = useAgencyColour ? agency : Guid.Empty;
            if (!_playerNameStyle.TryGetValue(playerStatus.PlayerName, out var entry) || entry.Version != version || entry.Agency != colourAgency)
            {
                var colour = useAgencyColour ? agencyStyle.TextColour : PlayerColorSystem.Singleton.GetPlayerColor(playerStatus.PlayerName);
                entry = new PlayerNameStyle
                {
                    Version = version,
                    Agency = colourAgency,
                    Style = new GUIStyle(GUI.skin.label)
                    {
                        normal = { textColor = colour },
                        hover = { textColor = colour },
                        active = { textColor = colour },
                        fontStyle = FontStyle.Bold,
                        stretchWidth = true,
                        wordWrap = false
                    }
                };
                _playerNameStyle[playerStatus.PlayerName] = entry;
            }

            // Slot reserved while the toggle is on: names line up and Layout/Repaint control counts always match.
            if (agenciesOn) AgencyBadge.DrawFlag(agency, 20, 12, true, entry.Style);
            GUILayout.Label(playerStatus.PlayerName, entry.Style);
            GUILayout.FlexibleSpace();
            DrawControlButton(playerStatus.PlayerName);
            DrawFlyAlongButton(playerStatus.PlayerName);
            var isInside = playerStatus.Building != KscBuilding.None && playerStatus.Building != KscBuilding.LaunchPad && playerStatus.Building != KscBuilding.Runway;
            GUILayout.Label(isInside ? LocalizationContainer.BuildingsText.In(playerStatus.Building) : playerStatus.DisplayText, _stateTextStyle);
            GUILayout.EndHorizontal();
            DrawRoles(playerStatus.PlayerName);
        }

        /// <summary>
        /// The pilot gives roles to each player aboard and takes them back. A passenger asks the pilot, gives the own ones back, and sees who
        /// has the others
        /// </summary>
        private static void DrawRoles(string playerName)
        {
            var aboard = AboardSystem.Singleton;
            // A player whose game hangs does not count as aboard, and the pilot can still take the roles back.
            if (!aboard.Others.ContainsKey(playerName) && !(aboard.IsPilot && AboardRoles.ToGive.Any(r => aboard.Roles.PlayerWith(r) == playerName))) return;
            if (!aboard.IsPilot && aboard.Pilot != playerName)
            {
                foreach (var role in AboardRoles.ToGive)
                    if (aboard.Roles.PlayerWith(role) == playerName) GUILayout.Label(role == AboardRole.Engineer ? Text.Engineer : Text.Navigator, _stateTextStyle);
                return;
            }

            GUILayout.BeginHorizontal();
            foreach (var role in AboardRoles.ToGive)
            {
                var player = aboard.Roles.PlayerWith(role);
                var has = player != null && player == (aboard.IsPilot ? playerName : SettingsSystem.CurrentSettings.PlayerName);
                var button = role == AboardRole.Engineer ? new GUIContent(Text.Engineer, Text.EngineerTooltip)
                    : new GUIContent(Text.Navigator, Text.NavigatorTooltip);
                if (GUILayout.Toggle(has, button, ToggleButtonStyle) == has) continue;

                if (has) aboard.Roles.TakeBack(role);
                else if (aboard.IsPilot) aboard.Requests.Answer(playerName, role, true, false);
                else aboard.Requests.Ask(role);
            }

            GUILayout.EndHorizontal();
        }

        private static void DrawControlButton(string playerName)
        {
            var aboard = AboardSystem.Singleton;
            if (!aboard.Others.ContainsKey(playerName)) return;

            if (aboard.IsPilot)
            {
                if (GUILayout.Button(Text.GiveControls)) aboard.Requests.Answer(playerName, AboardRole.Pilot, true, false);
            }
            else if (aboard.Pilot == playerName)
            {
                if (aboard.Requests.SecondsLeft is int seconds) GUILayout.Label($"{seconds} s");
                else if (GUILayout.Button(Text.AskForControls)) aboard.Requests.Ask(AboardRole.Pilot);
            }
        }

        #endregion

        #region Debug Section

        private static void DrawDebugSection()
        {
            GUILayout.BeginVertical();
            GUILayout.BeginHorizontal();
            DebugWindow.Singleton.Display = GUILayout.Toggle(DebugWindow.Singleton.Display, StatusTexts.DebugBtnTxt, ToggleButtonStyle);
            SystemsWindow.Singleton.Display = GUILayout.Toggle(SystemsWindow.Singleton.Display, StatusTexts.SystemsBtnTxt, ToggleButtonStyle);
            VesselsWindow.Singleton.Display = GUILayout.Toggle(VesselsWindow.Singleton.Display, StatusTexts.VesselsBtnTxt, ToggleButtonStyle);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            DrawDebugSwitches();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }

        private static void DrawDebugSwitches()
        {
            var d1 = GUILayout.Toggle(SettingsSystem.CurrentSettings.Debug1, StatusTexts.Debug1BtnTxt, ToggleButtonStyle);
            if (d1 != SettingsSystem.CurrentSettings.Debug1)
            {
                SettingsSystem.CurrentSettings.Debug1 = d1;
                SettingsSystem.SaveSettings();
            }
            var d2 = GUILayout.Toggle(SettingsSystem.CurrentSettings.Debug2, StatusTexts.Debug2BtnTxt, ToggleButtonStyle);
            if (d2 != SettingsSystem.CurrentSettings.Debug2)
            {
                SettingsSystem.CurrentSettings.Debug2 = d2;
                SettingsSystem.SaveSettings();
            }
            var d3 = GUILayout.Toggle(SettingsSystem.CurrentSettings.Debug3, StatusTexts.Debug3BtnTxt, ToggleButtonStyle);
            if (d3 != SettingsSystem.CurrentSettings.Debug3)
            {
                SettingsSystem.CurrentSettings.Debug3 = d3;
                SettingsSystem.SaveSettings();
            }
            var d4 = GUILayout.Toggle(SettingsSystem.CurrentSettings.Debug4, StatusTexts.Debug4BtnTxt, ToggleButtonStyle);
            if (d4 != SettingsSystem.CurrentSettings.Debug4)
            {
                SettingsSystem.CurrentSettings.Debug4 = d4;
                SettingsSystem.SaveSettings();
            }
            var d5 = GUILayout.Toggle(SettingsSystem.CurrentSettings.Debug5, StatusTexts.Debug5BtnTxt, ToggleButtonStyle);
            if (d5 != SettingsSystem.CurrentSettings.Debug5)
            {
                SettingsSystem.CurrentSettings.Debug5 = d5;
                SettingsSystem.SaveSettings();
            }
            var d6 = GUILayout.Toggle(SettingsSystem.CurrentSettings.Debug6, StatusTexts.Debug6BtnTxt, ToggleButtonStyle);
            if (d6 != SettingsSystem.CurrentSettings.Debug6)
            {
                SettingsSystem.CurrentSettings.Debug6 = d6;
                SettingsSystem.SaveSettings();
            }
            var d7 = GUILayout.Toggle(SettingsSystem.CurrentSettings.Debug7, StatusTexts.Debug7BtnTxt, ToggleButtonStyle);
            if (d7 != SettingsSystem.CurrentSettings.Debug7)
            {
                SettingsSystem.CurrentSettings.Debug7 = d7;
                SettingsSystem.SaveSettings();
            }
            var d8 = GUILayout.Toggle(SettingsSystem.CurrentSettings.Debug8, StatusTexts.Debug8BtnTxt, ToggleButtonStyle);
            if (d8 != SettingsSystem.CurrentSettings.Debug8)
            {
                SettingsSystem.CurrentSettings.Debug8 = d8;
                SettingsSystem.SaveSettings();
            }
            var d9 = GUILayout.Toggle(SettingsSystem.CurrentSettings.Debug9, StatusTexts.Debug9BtnTxt, ToggleButtonStyle);
            if (d9 != SettingsSystem.CurrentSettings.Debug9)
            {
                SettingsSystem.CurrentSettings.Debug9 = d9;
                SettingsSystem.SaveSettings();
            }

        }

        #endregion
    }
}
