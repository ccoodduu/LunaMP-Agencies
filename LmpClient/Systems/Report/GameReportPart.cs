using Ionic.Zip;
using Ionic.Zlib;
using LmpClient.Diagnostics;
using LmpClient.Systems.Agency;
using LmpClient.Systems.Mod;
using LmpClient.Systems.SettingsSys;
using LmpClient.Utilities;
using LmpCommon.Agency;
using LmpCommon.Report;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace LmpClient.Systems.Report
{
    /// <summary>
    /// What this game adds to a report. Made beside the main loop, so also when that stands still. Everything is cleaned here, before it goes anywhere.
    /// </summary>
    public class GameReportPart
    {
        private static readonly string[] HarmlessTexts =
        {
            nameof(SettingStructure.Language), nameof(SettingStructure.PlayerName), nameof(SettingStructure.SelectedFlag), nameof(SettingStructure.VoiceKey),
            nameof(SettingStructure.WalkingKerbal)
        };

        /// <summary>
        /// Null when the main loop did not answer
        /// </summary>
        public string[] State { get; set; }

        /// <summary>
        /// Since the last frame
        /// </summary>
        public double SecondsWithoutFrame { get; set; }

        public byte[] Picture { get; set; }

        /// <summary>
        /// By which the clock of the server is ahead of the one of this computer. Null without a server.
        /// </summary>
        public double? ServerIsAhead { get; set; }

        private static string Me => SettingsSystem.CurrentSettings.PlayerName;

        public byte[] Make()
        {
            GameLog.Session?.Flush(TimeSpan.FromSeconds(2));
            VesselSyncDiagnostics.Flush();
            return ReportFile.Fit(divisor =>
            {
                var cleaner = Cleaner();
                using (var stream = new MemoryStream())
                using (var zip = NewZip())
                {
                    void Add(string file, IEnumerable<string> lines) => zip.AddEntry(file, (name, content) =>
                    {
                        var writer = new StreamWriter(content, new UTF8Encoding(false));
                        foreach (var line in lines) writer.WriteLine(cleaner.Clean(line));
                        writer.Flush();
                    });

                    Add(ReportFile.About, About());
                    Add("settings.txt", SettingsText.Describe(SettingsSystem.CurrentSettings, HarmlessTexts));
                    Add("mods.txt", ModSystem.Singleton.ListMods());
                    void AddEnd(string file, string path, int bytes)
                    {
                        if (File.Exists(path)) Add(file, LogEnd.Read(path, bytes / divisor));
                    }

                    AddEnd("vessels.log", CommonUtil.CombinePaths(GameLog.Folder, "VesselSyncLog.txt"), ReportRules.OtherLogBytes);
                    if (GameLog.Session == null) AddEnd("KSP.log", CommonUtil.CombinePaths(MainSystem.KspPath, "KSP.log"), ReportRules.LogBytes);
                    else Add("KSP.log", GameLog.Session.Read(false, ReportRules.LogBytes / divisor));
                    if (GameLog.Session?.LastBegan != null)
                        Add("last-KSP.log", GameLog.Session.Read(true, (GameLog.Session.LastEndedBadly ? ReportRules.LogBytes : ReportRules.OtherLogBytes) / divisor));
                    foreach (var file in CrashFiles()) AddEnd(file.Key, file.Value, ReportRules.OtherLogBytes);
                    if (Picture != null) zip.AddEntry("picture.jpg", Picture);
                    zip.Save(stream);
                    return stream.ToArray();
                }
            });
        }

        public static ZipFile NewZip() => new ZipFile
        {
            AlternateEncoding = Encoding.UTF8,
            AlternateEncodingUsage = ZipOption.AsNecessary,
            CompressionLevel = CompressionLevel.Default,
            // Its threads damage some large files.
            ParallelDeflateThreshold = -1
        };

        /// <summary>
        /// What Unity wrote about the end of the last session. It makes a folder for each crash; the other file in there is a copy of the memory, where
        /// anything can be in.
        /// </summary>
        private static IEnumerable<KeyValuePair<string, string>> CrashFiles()
        {
            var session = GameLog.Session;
            if (session?.LastBegan == null || !session.LastEndedBadly) yield break;
            if (!string.IsNullOrEmpty(GameLog.UnityLog))
                yield return new KeyValuePair<string, string>("last-Player.log", CommonUtil.CombinePaths(Path.GetDirectoryName(GameLog.UnityLog), "Player-prev.log"));

            var crashes = CommonUtil.CombinePaths(Path.GetTempPath(), "Squad", "Kerbal Space Program", "Crashes");
            var last = !Directory.Exists(crashes) ? null : Directory.GetDirectories(crashes).OrderByDescending(Directory.GetLastWriteTimeUtc).FirstOrDefault();
            if (last != null && Directory.GetLastWriteTimeUtc(last) > session.LastBegan.Value.UtcDateTime)
                yield return new KeyValuePair<string, string>("last-crash.txt", CommonUtil.CombinePaths(last, "error.log"));
        }

        private IEnumerable<string> About()
        {
            yield return $"part of: the game of {Me}";
            yield return $"time: {ReportFile.Time(DateTimeOffset.Now)}";
            yield return $"build: {AgenciesBuild.Tag}, {typeof(MainSystem).Assembly.ManifestModule.ModuleVersionId}";
            if (ServerIsAhead.HasValue) yield return FormattableString.Invariant($"clock of the server is ahead by: {ServerIsAhead.Value:0.000} s");
            if (GameLog.Session?.LastBegan != null) yield return $"session before: began {ReportFile.Time(GameLog.Session.LastBegan.Value)}, {(GameLog.Session.LastEndedBadly ? "did not end properly" : "ended properly")}";
            yield return FormattableString.Invariant($"last frame: {SecondsWithoutFrame:0.0} s ago");
            if (State == null) yield return "THE GAME STANDS STILL: it hangs or loads, so its state is unknown";
            else foreach (var line in State) yield return line;
        }

        private static ReportCleaner Cleaner()
        {
            var cleaner = new ReportCleaner();
            cleaner.Hide(MainSystem.UniqueIdentifier, $"<id of {Me}>");
            foreach (AgencyInfo agency in AgencySystem.Singleton.KnownAgencies.Values)
                for (var i = 0; i < agency.MemberUniqueIds.Length && i < agency.MemberDisplayNames.Length; i++)
                    cleaner.Hide(agency.MemberUniqueIds[i], $"<id of {agency.MemberDisplayNames[i]}>");

            foreach (var server in SettingsSystem.CurrentSettings.Servers)
            {
                cleaner.HidePassword(server.Password);
                if (!IPAddress.TryParse(server.Address, out _) && server.Address != "localhost") cleaner.Hide(server.Address, "<server>");
            }

            cleaner.Hide(Environment.MachineName, "<computer>");
            // Many use their first name for both, and in paths it is taken out anyway.
            if (!string.Equals(Environment.UserName, Me, StringComparison.OrdinalIgnoreCase)) cleaner.Hide(Environment.UserName, "<user>");
            return cleaner;
        }
    }
}
