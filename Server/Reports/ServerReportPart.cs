using LmpCommon.Agency;
using LmpCommon.Report;
using LmpCommon.Time;
using Server.Agency;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Settings.Structures;
using Server.System;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using static System.FormattableString;

namespace Server.Reports
{
    /// <summary>
    /// What the server adds to a report: its log, its settings and what it knows about the players, without secrets
    /// </summary>
    public static class ServerReportPart
    {
        /// <summary>
        /// An older log has nothing to do with the problem.
        /// </summary>
        private static readonly TimeSpan LastRun = TimeSpan.FromHours(12);

        /// <summary>
        /// What everybody can read who joins
        /// </summary>
        private static readonly string[] HarmlessTexts =
        {
            nameof(GeneralSettings.SettingsStore.ServerName), nameof(GeneralSettings.SettingsStore.Description), nameof(GeneralSettings.SettingsStore.ServerMotd),
            nameof(GeneralSettings.SettingsStore.ConsoleIdentifier), nameof(GeneralSettings.SettingsStore.AgencyForNewPlayers),
            nameof(ConnectionSettings.SettingsStore.ListenAddress)
        };

        public static byte[] Make(bool leaveOutChat)
        {
            var about = About().ToArray();
            return ReportFile.Fit(divisor =>
            {
                var cleaner = Cleaner();
                using var stream = new MemoryStream();
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                {
                    void Add(string file, IEnumerable<string> lines)
                    {
                        using var writer = new StreamWriter(zip.CreateEntry(file, CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
                        foreach (var line in lines) writer.WriteLine(cleaner.Clean(line));
                    }

                    Add(ReportFile.About, about);
                    Add("settings.txt", Settings());
                    cleaner.LeaveOutChat = leaveOutChat;
                    Add("server.log", LogEnd.Read(LunaLog.LogFilename, ReportRules.LogBytes / divisor));
                    Add("craft.log", LogEnd.Read(Path.Combine(LunaLog.LogFolder, "audit", "CraftCreationAndRemoval.txt"), ReportRules.OtherLogBytes / divisor));
                    Add("mods.xml", LogEnd.Read(Path.Combine(ServerContext.ConfigDirectory, "LMPModControl.xml"), ReportRules.OtherLogBytes / divisor));
                    var before = LogBefore();
                    if (before != null)
                    {
                        // Nobody remembers who did not want chat in reports then.
                        cleaner.LeaveOutChat = true;
                        Add("server-before.log", LogEnd.Read(before, ReportRules.OtherLogBytes / divisor));
                    }
                }

                return stream.ToArray();
            });
        }

        /// <summary>
        /// A new file begins when the server starts and at midnight
        /// </summary>
        private static string LogBefore()
        {
            var current = Path.GetFullPath(LunaLog.LogFilename);
            return Directory.GetFiles(LunaLog.LogFolder, "lmpserver*.log").Where(f => Path.GetFullPath(f) != current && DateTime.UtcNow - File.GetLastWriteTimeUtc(f) < LastRun)
                .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        }

        private static ReportCleaner Cleaner()
        {
            var cleaner = new ReportCleaner();
            foreach (var client in ServerContext.Clients.Values.Where(c => c.Authenticated))
            {
                cleaner.Hide(client.UniqueIdentifier, $"<id of {client.PlayerName}>");
                var address = client.Endpoint.Address;
                if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
                if (!IPAddress.IsLoopback(address)) cleaner.Hide(address.ToString(), $"<address of {client.PlayerName}>");
            }

            foreach (var agency in AgencyStore.Agencies.Values.Select(a => a.ToInfo()))
                for (var i = 0; i < agency.MemberUniqueIds.Length && i < agency.MemberDisplayNames.Length; i++)
                    cleaner.Hide(agency.MemberUniqueIds[i], $"<id of {agency.MemberDisplayNames[i]}>");

            cleaner.HidePassword(GeneralSettings.SettingsStore.Password);
            cleaner.HidePassword(GeneralSettings.SettingsStore.AdminPassword);
            cleaner.Hide(DiscordSettings.SettingsStore.WebhookUrl, "<secret address>");
            cleaner.Hide(WebsiteSettings.SettingsStore.PublicName, "<name of the website>");
            cleaner.Hide(Environment.MachineName, "<computer>");
            return cleaner;
        }

        private static IEnumerable<string> Settings()
        {
            foreach (var settings in new object[]
                     {
                         ConnectionSettings.SettingsStore, CraftSettings.SettingsStore, DebugSettings.SettingsStore, DedicatedServerSettings.SettingsStore,
                         DiscordSettings.SettingsStore, GameplaySettings.SettingsStore, GeneralSettings.SettingsStore, IntervalSettings.SettingsStore,
                         LogSettings.SettingsStore, MasterServerSettings.SettingsStore, ScreenshotSettings.SettingsStore, WarpSettings.SettingsStore,
                         WebsiteSettings.SettingsStore
                     })
            {
                yield return $"--- {settings.GetType().Name.Replace("Definition", "")}";
                foreach (var line in SettingsText.Describe(settings, HarmlessTexts)) yield return line;
            }
        }

        private static IEnumerable<string> About()
        {
            yield return "part of: the server";
            yield return $"time: {ReportFile.Time(DateTimeOffset.UtcNow)}";
            yield return $"build: {AgenciesBuild.Tag}";
            yield return $"system: {RuntimeInformation.OSDescription}, {RuntimeInformation.FrameworkDescription}, {Environment.ProcessorCount} processors";
            yield return Invariant($"running for: {ServerContext.ServerClock.Elapsed:d\\.hh\\:mm\\:ss}");
            yield return $"memory: {Process.GetCurrentProcess().WorkingSet64 >> 20} MB";
            yield return Invariant($"clock corrected by: {-LunaNetworkTime.TimeDifference.TotalMilliseconds:0} ms");
            if (SharedClockSystem.Enabled)
            {
                var clock = SharedClockSystem.Info;
                yield return Invariant($"warp: {clock.State}, {clock.Segment.Rate}x, proposed by {clock.Proposer}, slowest {clock.Slowest}");
            }

            yield return $"vessels: {VesselStoreSystem.CurrentVessels.Count}";
            yield return "players:";
            foreach (var c in ClientRetriever.GetAuthenticatedClients())
            {
                var silent = (ServerContext.ServerClock.ElapsedMilliseconds - c.LastReceiveTime) / 1000.0;
                yield return Invariant($"  {c.PlayerName}: ping {c.Connection.AverageRoundtripTime * 1000:0} ms, here since {c.ConnectionTime:HH:mm:ss}, silent for {silent:0.0} s, ") +
                             $"{c.SendMessageQueue.Count} messages waiting, agency {AgencySystem.GetAgency(c.AgencyId)?.Name}, {c.PlayerStatus.StatusText} {c.PlayerStatus.VesselText}";
            }

            yield return "agencies:";
            foreach (var a in AgencyStore.Agencies.Values.Select(a => a.ToInfo()))
                yield return Invariant($"  {a.Name} ({a.Id}): {string.Join(", ", a.MemberDisplayNames)}; funds {a.Funds:0}, science {a.Science:0.0}, reputation {a.Reputation:0.0}");
            yield return "locks:";
            foreach (var l in LockSystem.LockQuery.GetAllLocks()) yield return $"  {l}";
        }
    }
}
