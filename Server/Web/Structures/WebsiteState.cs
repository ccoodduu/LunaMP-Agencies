using LmpCommon.Agency;
using LmpCommon.Enums;
using LmpCommon.Logbook;
using LmpCommon.Time;
using Newtonsoft.Json;
using Server.Agency;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Settings.Structures;
using Server.System;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace Server.Web.Structures
{
    /// <summary>
    /// Everything that the page shows. Names come from players: the page writes them as text, never as HTML.
    /// </summary>
    public static class WebsiteState
    {
        private static readonly TimeSpan CacheTime = TimeSpan.FromSeconds(1);
        private static readonly object CacheLock = new object();
        private static readonly Dictionary<bool, (DateTime Time, string Json)> Cache = new Dictionary<bool, (DateTime, string)>();

        /// <summary>
        /// Many visitors cost the server no more than one.
        /// </summary>
        public static string Get(bool host)
        {
            lock (CacheLock)
            {
                if (Cache.TryGetValue(host, out var cached) && DateTime.UtcNow - cached.Time < CacheTime) return cached.Json;
                var json = JsonConvert.SerializeObject(Build(host));
                Cache[host] = (DateTime.UtcNow, json);
                return json;
            }
        }

        /// <summary>
        /// After an action the host wants to see its effect.
        /// </summary>
        public static void Forget()
        {
            lock (CacheLock) Cache.Clear();
        }

        private static object Build(bool host)
        {
            var general = GeneralSettings.SettingsStore;
            var showCraft = host || !AgencyVisibilityStore.Enabled;
            var agencies = AgencyStore.Agencies.Values.Select(a => a.ToInfo()).ToDictionary(a => a.Id);
            return new
            {
                host,
                canLogIn = WebServer.Login.Possible,
                container = Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") == "true",
                refreshMs = Math.Max(1000, WebsiteSettings.SettingsStore.RefreshIntervalMs),
                name = general.ServerName,
                description = general.Description,
                build = AgenciesBuild.Tag,
                maxPlayers = general.MaxPlayers,
                clock = Clock(),
                players = ClientRetriever.GetAuthenticatedClients().OrderBy(c => c.PlayerName).Select(c => new
                {
                    name = c.PlayerName,
                    agency = AgencyName(agencies, c.AgencyId),
                    status = c.PlayerStatus.StatusText,
                    vessel = showCraft ? c.PlayerStatus.VesselText : "",
                    minutes = (int)(DateTime.UtcNow - c.ConnectionTime).TotalMinutes,
                    pingMs = (int)(Math.Max(0, c.Connection.AverageRoundtripTime) * 1000),
                }).ToArray(),
                agencies = agencies.Values.OrderBy(a => a.Name).Select(a => new
                {
                    name = a.Name,
                    members = a.MemberDisplayNames,
                    funds = a.Funds,
                    science = a.Science,
                    reputation = a.Reputation,
                    launches = a.VesselsLaunched,
                }).ToArray(),
                vesselsHidden = !showCraft,
                vessels = showCraft ? Vessels(agencies) : Array.Empty<object>(),
                goals = showCraft ? Goals(agencies) : Array.Empty<object>(),
                missions = showCraft ? Missions() : Array.Empty<object>(),
                settings = Settings(),
                memoryMb = host ? Process.GetCurrentProcess().WorkingSet64 / 1024 / 1024 : 0,
                log = host ? RecentLog.Lines : null,
            };
        }

        private static string AgencyName(IReadOnlyDictionary<Guid, AgencyInfo> agencies, Guid id) => agencies.TryGetValue(id, out var agency) ? agency.Name : "";

        private static object Clock()
        {
            var time = TimeUtil.TicksToSeconds(LunaNetworkTime.UtcNow.Ticks - TimeContext.StartTime.Ticks) + WarpContext.LatestSubspace.Time;
            if (!SharedClockSystem.Enabled) return new { time, rate = 1d, state = WarpSettings.SettingsStore.WarpMode.ToString(), proposer = "", slowest = "" };
            var shared = SharedClockSystem.Info;
            return new { time, rate = shared.Segment.Rate, state = shared.State.ToString(), proposer = shared.Proposer, slowest = shared.Slowest };
        }

        private static object[] Vessels(IReadOnlyDictionary<Guid, AgencyInfo> agencies)
        {
            var owners = AgencyVesselMap.Snapshot;
            return VesselStoreSystem.CurrentVessels.Select(v => new
            {
                name = v.Value.Fields.GetSingle("name")?.Value ?? "",
                type = v.Value.Fields.GetSingle("type")?.Value ?? "",
                situation = v.Value.Fields.GetSingle("sit")?.Value ?? "",
                body = v.Value.GetOrbitingBodyName(),
                agency = owners.TryGetValue(v.Key, out var owner) ? AgencyName(agencies, owner) : "",
            }).OrderBy(v => v.body).ThenBy(v => v.name).ToArray<object>();
        }

        private static object[] Goals(IReadOnlyDictionary<Guid, AgencyInfo> agencies) => agencies.Values.OrderBy(a => a.Name)
            .Select(a => new
            {
                agency = a.Name,
                goals = GoalSystem.Of(a.Id).Select(g => new { text = g.Text, done = g.Done, player = g.Done ? g.DoneBy : g.Player }).ToArray()
            }).Where(a => a.goals.Length > 0).ToArray<object>();

        private static object[] Missions() => MissionLogSystem.Latest(100).Reverse()
            .Select(e => new { time = e.Time, text = e.Describe(new MissionLogText()) }).ToArray<object>();

        private static object[] Settings()
        {
            var general = GeneralSettings.SettingsStore;
            var rows = new List<(string Name, string Value)>
            {
                ("Game", $"{general.GameMode}, {general.GameDifficulty}"),
                ("Time", WarpSettings.SettingsStore.WarpMode == WarpMode.Shared ? "One clock for everybody" : WarpSettings.SettingsStore.WarpMode.ToString()),
                ("Password to join", YesNo(ServerContext.UsePassword)),
                ("New players", general.AgencyForNewPlayers == "" ? "Get an agency of their own" : $"Join {general.AgencyForNewPlayers}"),
                ("Foreign craft", general.AgencyHideCraft ? "Hidden until detected" : general.AgencyVesselOwnership ? "Visible, only the owner flies them" : "Everybody flies everything"),
                ("Launch sites", general.AgencyOwnBases ? "The space center is open to everybody, the first to launch owns a base" : !general.AgencyLaunchSitesPerAgency ? "Open to everybody" : general.AgencyClaimLaunchSites ? "The first to launch owns the site" : "Assigned by the host"),
                ("DLC", string.Join(", ", new[] { general.DlcMakingHistory ? "Making History" : null, general.DlcBreakingGround ? "Breaking Ground" : null }.Where(d => d != null).DefaultIfEmpty("None"))),
                ("Mods are checked", YesNo(general.ModControl)),
                ("Cheats", YesNo(general.Cheats)),
                ("Parts per vessel", $"At most {general.MaxVesselParts}"),
            };
            return rows.Select(r => new { name = r.Name, value = r.Value }).ToArray<object>();
        }

        private static string YesNo(bool value) => value ? "Yes" : "No";
    }
}
