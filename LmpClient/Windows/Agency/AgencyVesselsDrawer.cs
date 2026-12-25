using LmpClient.Base;
using LmpClient.Systems.Agency;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Agency;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Windows.Agency
{
    public partial class AgencyWindow
    {
        private static Guid _selectedVessel;
        private static Guid _accessAgency;
        private static Guid _transferConfirmation;
        private static Guid _deleteConfirmation;
        // A sent deletion stays pending until the server answers (or 30 s pass), so it cannot be pressed twice.
        private static Guid _deleteRequest, _deleteRequestVessel;
        private static DateTime _deleteRequestSince;
        private static string _vesselSearch = string.Empty;
        private static Vector2 _vesselsScroll;
        private static Vector2 _vesselDetailsScroll;
        private static Vector2 _accessAgenciesScroll;
        private static Vector2 _dockRequestsScroll;
        private static GUIStyle _vesselText;
        private static GUIStyle _vesselHeading;
        private static GUIStyle _vesselButton;

        public static void ResetVesselOwnershipUi()
        {
            _selectedVessel = _accessAgency = _transferConfirmation = Guid.Empty;
            _deleteConfirmation = _deleteRequest = _deleteRequestVessel = Guid.Empty;
            _vesselSearch = string.Empty;
        }

        private static bool DeleteWaiting(AgencySystem system, Guid vessel)
        {
            if (_deleteRequest == Guid.Empty) return false;
            if (system.LatestOwnershipResult?.RequestId == _deleteRequest || (DateTime.UtcNow - _deleteRequestSince).TotalSeconds > 30)
            { _deleteRequest = _deleteRequestVessel = Guid.Empty; return false; }
            return _deleteRequestVessel == vessel;
        }

        // Called only by the agency system's main-thread notification routine.
        public static void NotifyDockRequest()
        {
            _tab = 4;
            Singleton.DisplayToggle = true;
        }

        private static void DrawVesselsTab()
        {
            if (_vesselText == null)
            {
                _vesselText = new GUIStyle(GUI.skin.label) { wordWrap = true };
                _vesselHeading = new GUIStyle(_vesselText) { fontStyle = FontStyle.Bold };
                _vesselButton = new GUIStyle(GUI.skin.button) { wordWrap = true };
            }
            if (!SettingsSystem.ServerSettings.AgencyVesselOwnership)
            {
                GUILayout.Label(Text.OwnershipOff, _vesselText);
                return;
            }
            var system = AgencySystem.Singleton;
            if (!system.OwnershipReady)
            {
                GUILayout.Label(Text.WaitingForOwnership, _vesselText);
                return;
            }
            var records = system.GetOwnershipSnapshot();
            var names = new Dictionary<Guid, string>();
            if (FlightGlobals.Vessels != null)
                foreach (var vessel in FlightGlobals.Vessels)
                    if (vessel != null && VisibilityClient.CanSee(vessel)) names[vessel.id] = vessel.vesselName ?? ShortVesselId(vessel.id);
            foreach (var id in records.Keys)
                if (!names.ContainsKey(id) && VisibilityClient.CanSee(id)) names[id] = string.Format(Text.NotLoaded, ShortVesselId(id));

            DrawDockRequests(names);
            GUILayout.Label(Text.Ownership, _vesselHeading);
            GUILayout.Label(Text.OwnershipMeans, _vesselText);
            GUILayout.BeginHorizontal();
            GUILayout.Label(Text.Search, GUILayout.Width(48));
            _vesselSearch = TextInput.Field(_vesselSearch);
            GUILayout.EndHorizontal();
            var compact = Screen.width < 620;
            if (compact) GUILayout.BeginVertical(); else GUILayout.BeginHorizontal();
            if (compact) GUILayout.BeginVertical(GUI.skin.box, GUILayout.Height(125));
            else GUILayout.BeginVertical(GUI.skin.box, GUILayout.Width(210));
            _vesselsScroll = GUILayout.BeginScrollView(_vesselsScroll);
            foreach (var entry in names.OrderBy(pair => pair.Value, StringComparer.OrdinalIgnoreCase))
            {
                records.TryGetValue(entry.Key, out var record);
                var ownerName = OwnershipAgencyName(record?.OwnerAgencyId ?? Guid.Empty);
                if (!string.IsNullOrEmpty(_vesselSearch) && entry.Value.IndexOf(_vesselSearch, StringComparison.OrdinalIgnoreCase) < 0
                    && ownerName.IndexOf(_vesselSearch, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (GUILayout.Toggle(_selectedVessel == entry.Key, entry.Value + "\n" + ownerName, _vesselButton) && _selectedVessel != entry.Key)
                {
                    _selectedVessel = entry.Key;
                    _transferConfirmation = Guid.Empty;
                    _deleteConfirmation = Guid.Empty;
                }
            }
            if (names.Count == 0) GUILayout.Label(Text.NoCraft, _vesselText);
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.BeginVertical(GUI.skin.box);
            _vesselDetailsScroll = GUILayout.BeginScrollView(_vesselDetailsScroll);
            if (_selectedVessel == Guid.Empty || !names.ContainsKey(_selectedVessel))
                GUILayout.Label(Text.ChooseCraft, _vesselText);
            else
            {
                records.TryGetValue(_selectedVessel, out var record);
                var owner = record?.OwnerAgencyId ?? Guid.Empty;
                GUILayout.Label(names[_selectedVessel], _vesselHeading);
                GUILayout.Label(OwnershipAgencyName(owner), _vesselText);
                GUILayout.Label(system.CanControlVessel(_selectedVessel) ? Text.CanFly : Text.CanSpectate, _vesselText);
                if (owner == Guid.Empty)
                {
                    GUILayout.Label(Text.ClaimMeans, _vesselText);
                    if (GUILayout.Button(Text.Claim, _vesselButton))
                        system.MessageSender.SendOwnershipCommand(VesselOwnershipOperation.Claim, _selectedVessel);
                }
                else
                {
                    GUILayout.Space(6);
                    GUILayout.Label(Text.CoOwners, _vesselHeading);
                    if (record != null)
                    {
                        foreach (var agencyId in record.CoOwnerAgencyIds)
                        {
                            GUILayout.BeginHorizontal();
                            GUILayout.Label(OwnershipAgencyName(agencyId), _vesselText);
                            if (system.CanManageVessel(_selectedVessel) && GUILayout.Button(Text.Remove, GUILayout.Width(68)))
                                system.MessageSender.SendOwnershipCommand(VesselOwnershipOperation.RemoveCoOwner, _selectedVessel, agencyId);
                            GUILayout.EndHorizontal();
                        }
                        if (record.CoOwnerAgencyIds.Count == 0) GUILayout.Label(Text.NoCoOwners, _vesselText);
                        GUILayout.Label(string.Format(Text.OfflinePolicyIs, _dockPolicyLabels[(int)record.DockingPolicy]), _vesselText);
                    }
                    if (system.CanManageVessel(_selectedVessel))
                    {
                        GUILayout.Space(6);
                        var deleting = DeleteWaiting(system, _selectedVessel);
                        var deleteEnabled = GUI.enabled;
                        GUI.enabled = deleteEnabled && !deleting;
                        if (GUILayout.Button(Text.DeleteCraft, _vesselButton)) _deleteConfirmation = _selectedVessel;
                        GUI.enabled = deleteEnabled;
                        if (deleting) GUILayout.Label(Text.WaitingForServer, _vesselText);
                        else if (_deleteConfirmation == _selectedVessel)
                        {
                            GUILayout.Label(string.Format(Text.DeleteMeans, names[_selectedVessel]), _vesselText);
                            GUILayout.BeginHorizontal();
                            if (GUILayout.Button(Text.ConfirmDelete, _vesselButton))
                            {
                                _deleteRequest = system.MessageSender.SendOwnershipCommand(VesselOwnershipOperation.Delete, _selectedVessel);
                                _deleteRequestVessel = _selectedVessel; _deleteRequestSince = DateTime.UtcNow;
                                _deleteConfirmation = Guid.Empty;
                            }
                            if (GUILayout.Button(Text.Cancel)) _deleteConfirmation = Guid.Empty;
                            GUILayout.EndHorizontal();
                        }
                        GUILayout.Space(6);
                        GUILayout.Label(Text.OfflinePolicy, _vesselHeading);
                        var currentPolicy = record == null ? 0 : (int)record.DockingPolicy;
                        var selectedPolicy = GUILayout.Toolbar(currentPolicy, _dockPolicyLabels);
                        if (selectedPolicy != currentPolicy)
                            system.MessageSender.SendOwnershipCommand(VesselOwnershipOperation.SetDockingPolicy, _selectedVessel, Guid.Empty, (VesselDockingPolicy)selectedPolicy);
                        GUILayout.Label(Text.OnlinePolicy, _vesselText);
                        GUILayout.Space(6);
                        GUILayout.Label(Text.ChooseAgency, _vesselHeading);
                        _accessAgenciesScroll = GUILayout.BeginScrollView(_accessAgenciesScroll, GUILayout.Height(95));
                        foreach (var agency in system.KnownAgencies.Values.Where(a => a.Id != owner).OrderBy(a => a.Name))
                            if (GUILayout.Toggle(_accessAgency == agency.Id, agency.Name, _vesselButton) && _accessAgency != agency.Id)
                            { _accessAgency = agency.Id; _transferConfirmation = Guid.Empty; }
                        GUILayout.EndScrollView();
                        var enabled = GUI.enabled;
                        GUI.enabled = enabled && _accessAgency != Guid.Empty && system.KnownAgencies.ContainsKey(_accessAgency) && _accessAgency != owner;
                        if (GUILayout.Button(Text.AddCoOwner, _vesselButton))
                            system.MessageSender.SendOwnershipCommand(VesselOwnershipOperation.AddCoOwner, _selectedVessel, _accessAgency);
                        if (GUILayout.Button(Text.HandOver, _vesselButton)) _transferConfirmation = _accessAgency;
                        GUI.enabled = enabled;
                        if (_transferConfirmation != Guid.Empty)
                        {
                            GUILayout.Label(string.Format(Text.HandOverMeans, OwnershipAgencyName(_transferConfirmation)), _vesselText);
                            GUILayout.BeginHorizontal();
                            if (GUILayout.Button(Text.ConfirmHandOver, _vesselButton))
                            {
                                system.MessageSender.SendOwnershipCommand(VesselOwnershipOperation.Transfer, _selectedVessel, _transferConfirmation);
                                _transferConfirmation = Guid.Empty;
                            }
                            if (GUILayout.Button(Text.Cancel)) _transferConfirmation = Guid.Empty;
                            GUILayout.EndHorizontal();
                        }
                    }
                    else GUILayout.Label(Text.OnlyOwner, _vesselText);
                }
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            if (compact) GUILayout.EndVertical(); else GUILayout.EndHorizontal();
            var result = system.LatestOwnershipResult;
            if (result != null) GUILayout.Label(string.Format(Text.ServerSays, result.Reason), _vesselText);
            GUILayout.Label(Text.AfterConfirmation, _vesselText);
        }

        private static void DrawDockRequests(IReadOnlyDictionary<Guid, string> names)
        {
            var system = AgencySystem.Singleton;
            var requests = system.GetDockRequests().OrderBy(r => r.Status == DockConsentStatus.Pending ? 0 : 1)
                .ThenBy(r => r.ExpiresUtcTicks).ToArray();
            if (requests.Length == 0) return;
            _dockRequestsScroll = GUILayout.BeginScrollView(_dockRequestsScroll, GUILayout.Height(Math.Min(180, requests.Length * 115)));
            foreach (var request in requests)
            {
                var seconds = Math.Max(0, (int)Math.Ceiling((request.ExpiresUtcTicks - DateTime.UtcNow.Ticks) / (double)TimeSpan.TicksPerSecond));
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label(string.Format(Text.Docking, VesselDisplayName(names, request.SourceVesselId), VesselDisplayName(names, request.TargetVesselId)), _vesselHeading);
                if (request.RequesterAgencyId != system.MyAgencyId && request.Status == DockConsentStatus.Pending && seconds > 0)
                {
                    GUILayout.Label(string.Format(Text.DockRequest, request.RequesterName, OwnershipAgencyName(request.RequesterAgencyId), seconds), _vesselText);
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button(Text.AllowOnce)) system.MessageSender.RespondDock(request.RequestId, true);
                    if (GUILayout.Button(Text.Decline)) system.MessageSender.RespondDock(request.RequestId, false);
                    GUILayout.EndHorizontal();
                }
                else GUILayout.Label(request.Status == DockConsentStatus.Granted && seconds > 0 ? string.Format(Text.DockGranted, seconds)
                    : request.Status == DockConsentStatus.Pending && seconds > 0 ? string.Format(Text.DockWaiting, seconds)
                    : NameOf(request.Status) + ": " + request.Reason, _vesselText);
                GUILayout.EndVertical();
            }
            GUILayout.EndScrollView();
        }

        private static string OwnershipAgencyName(Guid id) => id == Guid.Empty ? Text.Ownerless :
            AgencySystem.Singleton.KnownAgencies.TryGetValue(id, out var agency) ? agency.Name : string.Format(Text.UnknownAgency, ShortVesselId(id));
        private static string NameOf(DockConsentStatus status)
        {
            switch (status)
            {
                case DockConsentStatus.Pending: return Text.Pending;
                case DockConsentStatus.Granted: return Text.Granted;
                case DockConsentStatus.Denied: return Text.Denied;
                case DockConsentStatus.Expired: return Text.Expired;
                case DockConsentStatus.Cancelled: return Text.Cancelled;
                case DockConsentStatus.Consumed: return Text.Consumed;
                case DockConsentStatus.Completed: return Text.Completed;
                case DockConsentStatus.RecoveryRequired: return Text.RecoveryRequired;
                default: return Text.Rejected;
            }
        }
        private static string ShortVesselId(Guid id) => id.ToString("N").Substring(0, 8);
        private static string VesselDisplayName(IReadOnlyDictionary<Guid, string> names, Guid id) => names.TryGetValue(id, out var name) ? name : ShortVesselId(id);
    }
}
