using LmpClient.Base;
using LmpClient.Systems.Agency;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Message.Types;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Windows.Admin
{
    public partial class AdminWindow
    {
        private static Guid _launchAgency;
        private static string _launchSearch = string.Empty;
        private static Vector2 _launchAgencyScroll;
        private static Vector2 _launchSiteScroll;
        private static string _confirmSite;
        private static Guid _confirmFrom;
        private static Guid _confirmTo;
        private static bool _confirmUnassign;
        private static GUIStyle _launchText;
        private static GUIStyle _launchHeading;

        public static void ResetLaunchSitesUi()
        {
            _launchAgency = Guid.Empty;
            _confirmSite = null;
            _launchSearch = string.Empty;
        }

        private static void DrawLaunchSitesTab()
        {
            if (_launchText == null)
            {
                _launchText = new GUIStyle(GUI.skin.label) { wordWrap = true };
                _launchHeading = new GUIStyle(_launchText) { fontStyle = FontStyle.Bold };
            }
            var system = AgencySystem.Singleton;
            var snapshot = system.LaunchSitesSnapshot;
            var agencies = system.KnownAgencies.Values.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToArray();
            var selected = agencies.FirstOrDefault(a => a.Id == _launchAgency);

            GUILayout.Label(Text.Assignments, _launchHeading);
            GUILayout.Label(SettingsSystem.ServerSettings.AgencyLaunchSitesPerAgency
                ? SettingsSystem.ServerSettings.AgencyOwnBases
                    ? Text.FirstComesToBase
                    : SettingsSystem.ServerSettings.AgencyClaimLaunchSites
                        ? Text.FirstComes
                        : Text.OnlyAssigned
                : Text.NotEnforced, _launchText);
            if (!snapshot.Ready)
            {
                GUILayout.Label(Text.WaitingForSites, _launchText);
                _confirmSite = null;
                return;
            }
            if (KkLaunchSiteIntegration.State == KkIntegrationState.Unsupported)
                GUILayout.Label(string.Format(Text.KonstructsBroken, KkLaunchSiteIntegration.DiagnosticReason), _launchText);

            GUILayout.Space(6);
            var compact = Screen.width < 620;
            if (compact) GUILayout.BeginVertical();
            else GUILayout.BeginHorizontal();
            if (compact) GUILayout.BeginVertical(GUI.skin.box, GUILayout.Height(110));
            else GUILayout.BeginVertical(GUI.skin.box, GUILayout.Width(190));
            GUILayout.Label(Text.ChooseAgency, _launchHeading);
            _launchAgencyScroll = GUILayout.BeginScrollView(_launchAgencyScroll);
            foreach (var agency in agencies)
            {
                var count = snapshot.Assignments.Count(pair => pair.Value == agency.Id);
                var label = agency.Name + "\n" + string.Format(count == 1 ? Text.OneSite : Text.SiteCount, count) + (agency.IsSolo ? " · solo" : "");
                if (GUILayout.Toggle(agency.Id == _launchAgency, label, GUI.skin.button) && agency.Id != _launchAgency)
                {
                    _launchAgency = agency.Id;
                    _confirmSite = null;
                }
            }
            if (agencies.Length == 0) GUILayout.Label(Text.NoAgencies, _launchText);
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(Text.AssignSites, _launchHeading);
            GUILayout.BeginHorizontal();
            GUILayout.Label(Text.Search, GUILayout.Width(45));
            _launchSearch = TextInput.Field(_launchSearch ?? string.Empty);
            if (GUILayout.Button(Text.Refresh, GUILayout.Width(70))) LaunchSiteCatalog.RequestRefresh();
            GUILayout.EndHorizontal();
            GUILayout.Label(selected == null ? Text.SelectFirst : string.Format(Text.AssigningTo, selected.Name), _launchText);
            if (!IsPasswordSet()) GUILayout.Label(Text.EnterPassword, _launchText);

            var catalog = LaunchSiteCatalog.GetSnapshot();
            var loaded = catalog.GroupBy(site => site.Id, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
            var ids = loaded.Keys.Concat(snapshot.Assignments.Keys).Distinct(StringComparer.Ordinal)
                .Where(id => string.IsNullOrEmpty(_launchSearch) || id.IndexOf(_launchSearch, StringComparison.OrdinalIgnoreCase) >= 0
                    || (loaded.TryGetValue(id, out var entry) && entry.Name.IndexOf(_launchSearch, StringComparison.OrdinalIgnoreCase) >= 0))
                .OrderBy(id => id, StringComparer.Ordinal).ToArray();
            _launchSiteScroll = GUILayout.BeginScrollView(_launchSiteScroll);
            foreach (var id in ids)
            {
                loaded.TryGetValue(id, out var entry);
                snapshot.Assignments.TryGetValue(id, out var owner);
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label(entry?.Name ?? id, _launchHeading);
                if (entry != null && entry.Name != id) GUILayout.Label(id, _launchText);
                GUILayout.Label(entry == null ? Text.NotLoaded : entry.Source, _launchText);
                GUILayout.Label(owner == Guid.Empty ? Text.Unassigned : string.Format(Text.AssignedTo, AgencyLabel(owner)), _launchText);
                GUILayout.BeginHorizontal();
                var enabled = GUI.enabled;
                GUI.enabled = enabled && IsPasswordSet() && selected != null && entry != null && owner != _launchAgency;
                if (GUILayout.Button(owner == Guid.Empty ? Text.Assign : Text.Move))
                {
                    if (owner == Guid.Empty) SendAdmin(AgencyAdminOp.AssignLaunchSite, _launchAgency, id, 0);
                    else ConfirmLaunchChange(id, owner, _launchAgency, false);
                }
                GUI.enabled = enabled && IsPasswordSet() && owner != Guid.Empty;
                if (GUILayout.Button(Text.Unassign, GUILayout.Width(80))) ConfirmLaunchChange(id, owner, Guid.Empty, true);
                GUI.enabled = enabled;
                GUILayout.EndHorizontal();

                if (_confirmSite == id)
                {
                    if (owner != _confirmFrom || (!_confirmUnassign && _launchAgency != _confirmTo)) _confirmSite = null;
                    else DrawLaunchConfirmation(id, snapshot.Assignments);
                }
                GUILayout.EndVertical();
            }
            if (ids.Length == 0) GUILayout.Label(Text.NoMatch, _launchText);
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            if (compact) GUILayout.EndVertical();
            else GUILayout.EndHorizontal();
            GUILayout.Label(Text.ListMeans, _launchText);
            if (!string.IsNullOrEmpty(system.LatestServerReply))
                GUILayout.Label(string.Format(Text.LastReply, system.LatestServerReply), _launchText);
        }

        private static string AgencyLabel(Guid id)
            => AgencySystem.Singleton.KnownAgencies.TryGetValue(id, out var agency) ? agency.Name : id.ToString("N").Substring(0, 8);

        private static void ConfirmLaunchChange(string site, Guid from, Guid to, bool unassign)
        {
            _confirmSite = site;
            _confirmFrom = from;
            _confirmTo = to;
            _confirmUnassign = unassign;
        }

        private static void DrawLaunchConfirmation(string id, IReadOnlyDictionary<string, Guid> assignments)
        {
            GUILayout.Label(_confirmUnassign
                ? string.Format(Text.ConfirmRemoval, AgencyLabel(_confirmFrom))
                : string.Format(Text.ConfirmMoving, AgencyLabel(_confirmFrom), AgencyLabel(_confirmTo)), _launchText);
            if (assignments.Count(pair => pair.Value == _confirmFrom) == 1)
                GUILayout.Label(Text.LeavesNone, _launchText);
            GUILayout.BeginHorizontal();
            var enabled = GUI.enabled;
            GUI.enabled = enabled && IsPasswordSet();
            if (GUILayout.Button(_confirmUnassign ? Text.ConfirmUnassign : Text.ConfirmMove))
            {
                SendAdmin(_confirmUnassign ? AgencyAdminOp.UnassignLaunchSite : AgencyAdminOp.AssignLaunchSite,
                    _confirmUnassign ? _confirmFrom : _confirmTo, id, 0);
                _confirmSite = null;
            }
            GUI.enabled = enabled;
            if (GUILayout.Button(Text.Cancel)) _confirmSite = null;
            GUILayout.EndHorizontal();
        }
    }
}
