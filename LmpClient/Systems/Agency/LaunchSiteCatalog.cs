using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using LmpClient.Localization;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Agency;
using LmpCommon.Enums;
using UnityEngine;

namespace LmpClient.Systems.Agency
{
    public sealed class LaunchSiteCatalogEntry
    {
        public string Id { get; }
        public string Name { get; }
        public string Source { get; }
        internal LaunchSiteCatalogEntry(string id, string name, string source) { Id = id; Name = name; Source = source; }
    }

    public static class LaunchSiteAccess
    {
        public static bool Enabled => MainSystem.NetworkState >= ClientState.Handshaking && SettingsSystem.ServerSettings.AgencyLaunchSitesPerAgency;
        public static bool CanLaunch(string siteId) => GetBlockReason(siteId) == null;
        public static string GetBlockReason(string siteId)
        {
            if (!Enabled) return null;
            var agency = AgencySystem.Singleton;
            var snapshot = agency.LaunchSitesSnapshot;
            if (!snapshot.Ready) return LocalizationContainer.AgencyMessageText.WaitingForSites;
            if (agency.MyAgencyId == Guid.Empty) return LocalizationContainer.AgencyMessageText.NoAgency;
            if (!agency.IsLaunchSiteAllowed(siteId))
            {
                if (SettingsSystem.ServerSettings.AgencyOwnBases)
                    return string.Format(LocalizationContainer.AgencyMessageText.OthersBase, AgencyLaunchSitePolicy.BaseOf(siteId),
                        NameOf(AgencyLaunchSitePolicy.OwnerOfBase(siteId, snapshot.Assignments)));
                if (!SettingsSystem.ServerSettings.AgencyClaimLaunchSites || siteId == null || !snapshot.Assignments.TryGetValue(siteId, out var owner))
                    return LocalizationContainer.AgencyMessageText.NotYourSite;
                var mine = string.Join(", ", snapshot.Assignments.Where(site => site.Value == agency.MyAgencyId).Select(site => site.Key).ToArray());
                var text = LocalizationContainer.AgencyMessageText;
                return string.Format(mine.Length > 0 ? text.OthersSite : text.OthersSiteChooseFree, siteId, NameOf(owner), mine);
            }
            if (KkLaunchSiteIntegration.IsKkSite(siteId) && KkLaunchSiteIntegration.State != KkIntegrationState.Ready)
                return LocalizationContainer.AgencyMessageText.KonstructsBroken;
            return null;
        }
        internal static string NameOf(Guid agency) => AgencySystem.Singleton.KnownAgencies.TryGetValue(agency, out var info) ? info.Name : LocalizationContainer.AgencyMessageText.AnotherAgency;
        internal static bool Deny(string siteId)
        {
            var reason = GetBlockReason(siteId);
            if (reason == null) return false;
            ScreenMessages.PostScreenMessage(reason, 5f, ScreenMessageStyle.UPPER_CENTER);
            LunaLog.Log("[LMP]: Launch refused: " + reason);
            Diagnostics.PlaytestDiagnostics.Write("client.launch.denied", () => $"site={siteId} agency={AgencySystem.Singleton.MyAgencyId} reason={reason}");
            return true;
        }
    }

    public static class LaunchSiteCatalog
    {
        public const string FromKk = "Kerbal Konstructs";
        private static IReadOnlyList<LaunchSiteCatalogEntry> snapshot = Array.AsReadOnly(new LaunchSiteCatalogEntry[0]);
        private static int dirty = 1;
        private static int generation;
        private static GameScenes lastScene;
        private static bool lastEnabled;
        private static bool lastAppliedEnabled;
        private static DateTime retryAfter;
        public static IReadOnlyList<LaunchSiteCatalogEntry> GetSnapshot() => Volatile.Read(ref snapshot);
        public static void RequestRefresh() { Interlocked.Increment(ref generation); Interlocked.Exchange(ref dirty, 1); }

        // Invoked by MainSystem.Update postfix, including after disconnect, to restore vanilla lists.
        internal static void Tick()
        {
            if (lastScene != HighLogic.LoadedScene || lastEnabled != LaunchSiteAccess.Enabled)
            {
                lastScene = HighLogic.LoadedScene;
                lastEnabled = LaunchSiteAccess.Enabled;
                RequestRefresh();
            }
            if (DateTime.UtcNow < retryAfter || Interlocked.Exchange(ref dirty, 0) == 0) return;
            var operation = "catalog";
            try
            {
                if (PSystemSetup.Instance == null) { Retry(); return; }
                var sites = new Dictionary<string, LaunchSiteCatalogEntry>(StringComparer.Ordinal);
                AddStock(sites, ReadMember(PSystemSetup.Instance, "SpaceCenterFacilities") as IEnumerable);
                AddStock(sites, ReadMember(PSystemSetup.Instance, "LaunchSites") as IEnumerable);
                foreach (var site in KkLaunchSiteIntegration.Sites())
                {
                    var id = KkLaunchSiteIntegration.SiteId(site);
                    if (string.IsNullOrEmpty(id)) continue;
                    // KK also wraps KSC. Keep these ordinary stock sites even if optional KK is unsupported.
                    if (id == "LaunchPad" || id == "Runway") continue;
                    sites[id] = new LaunchSiteCatalogEntry(id, id, FromKk);
                }
                Volatile.Write(ref snapshot, Array.AsReadOnly(sites.Values.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToArray()));
                var refreshComplete = !KkLaunchSiteIntegration.CatalogPending;
                if (LaunchSiteAccess.Enabled || lastAppliedEnabled)
                {
                    operation = "kk-registration";
                    refreshComplete &= KkLaunchSiteIntegration.Refresh(Volatile.Read(ref generation));
                    if (HighLogic.LoadedScene == GameScenes.EDITOR)
                    {
                        operation = "stock-registration";
                        AccessTools.Method(typeof(EditorDriver), "setupValidLaunchSites", Type.EmptyTypes)?.Invoke(null, null);
                    }
                    if (HighLogic.LoadedScene == GameScenes.EDITOR || HighLogic.LoadedScene == GameScenes.SPACECENTER)
                    {
                        var controller = AccessTools.TypeByName("KSP.UI.UILaunchsiteController");
                        if (controller != null)
                            foreach (var instance in Resources.FindObjectsOfTypeAll(controller))
                            {
                                // FindObjectsOfTypeAll includes prefab assets and objects whose Start has not run.
                                var component = instance as Component;
                                if (!component || !component.gameObject.scene.IsValid() ||
                                    ReadMember(instance, "launchPadItems") == null ||
                                    ReadMember(instance, "selectedToggleGroup") == null) continue;
                                operation = "stock-selector-reset";
                                AccessTools.Method(controller, "resetItems", Type.EmptyTypes)?.Invoke(instance, null);
                            }
                    }
                }
                lastAppliedEnabled = LaunchSiteAccess.Enabled || (!refreshComplete && lastAppliedEnabled);
                if (!refreshComplete) Retry();
                Diagnostics.PlaytestDiagnostics.Write("client.launch.refresh", () => $"enabled={lastEnabled} catalog={sites.Count} kk={KkLaunchSiteIntegration.State}");
            }
            catch (Exception e)
            {
                Diagnostics.PlaytestDiagnostics.Write("client.launch.refresh-error", () =>
                    $"operation={operation} scene={HighLogic.LoadedScene} kk={KkLaunchSiteIntegration.State} error={e.GetBaseException()}");
                Retry();
            }
        }
        private static void Retry() { retryAfter = DateTime.UtcNow.AddSeconds(2); Interlocked.Exchange(ref dirty, 1); }
        private static void AddStock(IDictionary<string, LaunchSiteCatalogEntry> sites, IEnumerable loaded)
        {
            if (loaded == null) return;
            foreach (var site in loaded)
            {
                var id = ReadMember(site, "name") as string;
                if (string.IsNullOrEmpty(id)) continue;
                var name = ReadMember(site, "facilityDisplayName") as string ?? ReadMember(site, "launchSiteName") as string ?? id;
                sites[id] = new LaunchSiteCatalogEntry(id, KSP.Localization.Localizer.Format(name), "Stock");
            }
        }
        internal static object ReadMember(object value, string name)
        {
            if (value == null) return null;
            var type = value.GetType();
            return AccessTools.Field(type, name)?.GetValue(value) ?? AccessTools.Property(type, name)?.GetValue(value, null);
        }
    }
}
