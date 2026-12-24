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
            GUILayout.Label("YOUR LAUNCH SITES");
            if (!snapshot.Ready)
                GUILayout.Label("Waiting for the server's assignments. Launching is locked.", _allowedSitesText);
            else
            {
                var sites = snapshot.Assignments.Where(pair => pair.Value == agencyId)
                    .Select(pair => pair.Key).OrderBy(id => id, StringComparer.Ordinal).ToArray();
                if (sites.Length == 0)
                    GUILayout.Label(SettingsSystem.ServerSettings.AgencyClaimLaunchSites
                        ? "None yet. The first launch site you launch from becomes yours, if nobody owns it."
                        : "No launch sites assigned. Ask an admin to assign a site before launching.", _allowedSitesText);
                else
                {
                    GUILayout.Label(sites.Length + (sites.Length == 1 ? " assigned site" : " assigned sites"));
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
            GUILayout.Label("BASES AWAY FROM THE SPACE CENTER");
            var bases = LaunchSiteCatalog.GetSnapshot().Where(site => site.Source == LaunchSiteCatalog.FromKk).Select(site => site.Id).Concat(snapshot.Assignments.Keys)
                .Where(id => !AgencyLaunchSitePolicy.IsSpaceCenter(id)).GroupBy(AgencyLaunchSitePolicy.BaseOf).OrderBy(b => b.Key, StringComparer.Ordinal)
                .Select(b => (Name: b.Key, Owner: AgencyLaunchSitePolicy.OwnerOfBase(b.First(), snapshot.Assignments))).ToArray();
            GUILayout.Label(bases.Length == 0
                ? "Your game has none. They need the mod Kerbal Konstructs."
                : bases.Any(b => b.Owner == agencyId)
                    ? "Only your agency launches from your base."
                    : "The first free base you launch from becomes yours. You choose the launch site in the editor.", _allowedSitesText);
            foreach (var (name, owner) in bases)
                GUILayout.Label($"{name}: {(owner == agencyId ? "yours" : owner == Guid.Empty ? "free" : LaunchSiteAccess.NameOf(owner))}", _allowedSitesText);
            GUILayout.EndVertical();
        }
    }
}
