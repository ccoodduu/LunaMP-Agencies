using LmpClient.Systems.Agency;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Agency;
using System;
using System.Linq;
using UnityEngine;

namespace LmpClient.Windows.Agency
{
    public partial class AgencyWindow
    {
        private static Vector2 _allowedSitesScroll;
        private static GUIStyle _allowedSitesText;

        private static void DrawLaunchSitesSummary(Guid agencyId)
        {
            if (!SettingsSystem.ServerSettings.AgencyLaunchSitesPerAgency) return;
            if (_allowedSitesText == null) _allowedSitesText = new GUIStyle(GUI.skin.label) { wordWrap = true };
            var snapshot = AgencySystem.Singleton.LaunchSitesSnapshot;
            if (SettingsSystem.ServerSettings.AgencyOwnBases)
            {
                DrawBases(agencyId, snapshot);
                return;
            }

            GUILayout.Space(8);
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(Text.YourSites);
            if (!snapshot.Ready)
                GUILayout.Label(Text.WaitingForSites, _allowedSitesText);
            else
            {
                var sites = snapshot.Assignments.Where(pair => pair.Value == agencyId)
                    .Select(pair => pair.Key).OrderBy(id => id, StringComparer.Ordinal).ToArray();
                if (sites.Length == 0)
                    GUILayout.Label(SettingsSystem.ServerSettings.AgencyClaimLaunchSites
                        ? Text.NoSiteYet
                        : Text.NoSite, _allowedSitesText);
                else
                {
                    GUILayout.Label(sites.Length == 1 ? Text.OneSite : string.Format(Text.SiteCount, sites.Length));
                    _allowedSitesScroll = GUILayout.BeginScrollView(_allowedSitesScroll, false, false, GUILayout.Height(100));
                    foreach (var site in sites) GUILayout.Label(site, _allowedSitesText, GUILayout.Width(Mathf.Max(200, Singleton.WindowRect.width - 80)));
                    GUILayout.EndScrollView();
                }
            }
            GUILayout.EndVertical();
        }

        private static void DrawBases(Guid agencyId, AgencyLaunchSiteSnapshot snapshot)
        {
            GUILayout.Space(8);
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(Text.Bases);
            var bases = LaunchSiteCatalog.GetSnapshot().Where(site => site.Source == LaunchSiteCatalog.FromKk).Select(site => site.Id).Concat(snapshot.Assignments.Keys)
                .Where(id => !AgencyLaunchSitePolicy.IsSpaceCenter(id)).GroupBy(AgencyLaunchSitePolicy.BaseOf).OrderBy(b => b.Key, StringComparer.Ordinal)
                .Select(b => (Name: b.Key, Owner: AgencyLaunchSitePolicy.OwnerOfBase(b.First(), snapshot.Assignments))).ToArray();
            GUILayout.Label(bases.Length == 0
                ? Text.NoBases
                : bases.Any(b => b.Owner == agencyId)
                    ? Text.YourBase
                    : Text.NoBaseYet, _allowedSitesText);
            foreach (var (name, owner) in bases)
                GUILayout.Label($"{name}: {(owner == agencyId ? Text.BaseIsYours : owner == Guid.Empty ? Text.BaseIsFree : LaunchSiteAccess.NameOf(owner))}", _allowedSitesText);
            GUILayout.EndVertical();
        }
    }
}
