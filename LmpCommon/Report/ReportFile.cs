using LmpCommon.Agency;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace LmpCommon.Report
{
    /// <summary>
    /// How a report is laid out. The game and the server write it with different zip libraries.
    /// </summary>
    public static class ReportFile
    {
        public const string Cover = "report.txt", About = "about.txt";

        /// <summary>
        /// For people and for tools/report.py
        /// </summary>
        public static string Time(DateTimeOffset time) => time.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture);

        public static string Name(DateTime time) => $"report {time.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture)}.zip";

        /// <summary>
        /// Makes a part again with half of the logs until it is small enough. Null when nothing helps.
        /// </summary>
        /// <param name="make">Gets by what to divide the length of the logs</param>
        public static byte[] Fit(Func<int, byte[]> make)
        {
            for (var divisor = 1; divisor <= 64; divisor *= 4)
            {
                var part = make(divisor);
                if (part.Length <= ReportRules.PartBytes) return part;
            }

            return null;
        }

        /// <summary>
        /// The files of a report: the cover, and the parts as they came
        /// </summary>
        public static Dictionary<string, byte[]> Bind(ReportInbox inbox, string askedBy, string text)
        {
            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            var cover = new List<string>
            {
                "Open this with tools/report.py of LunaMP-Agencies, or unpack the zips in it.",
                "",
                $"made: {Time(DateTimeOffset.Now)}",
                $"build: {AgenciesBuild.Tag}",
                $"asked by: {(askedBy == "" ? "the host, on the server" : askedBy)}",
                $"what went wrong: {(OneLine(text) == "" ? "(nothing written)" : OneLine(text))}"
            };
            foreach (var owner in inbox.Owners.OrderBy(o => o, StringComparer.Ordinal))
            {
                var part = inbox.PartOf(owner);
                var file = part == null ? null : FreeName(files, owner);
                if (file != null) files[file] = part;
                cover.Add($"part of {(owner == ReportInbox.Server ? "the server" : $"the game of {owner}")}: {file ?? "missing, " + WhyNot(inbox.StateOf(owner))}");
            }

            files[Cover] = Encoding.UTF8.GetBytes(string.Join("\r\n", cover) + "\r\n");
            return files;
        }

        private static string FreeName(Dictionary<string, byte[]> files, string owner)
        {
            var name = owner == ReportInbox.Server ? "server" : "game " + new string(owner.Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : ' ').ToArray()).Trim();
            var free = name;
            for (var i = 2; files.ContainsKey(free + ".zip"); i++) free = $"{name} {i}";
            return free + ".zip";
        }

        private static string WhyNot(ReportPartState state)
        {
            switch (state)
            {
                case ReportPartState.Declined: return "the player does not share the log";
                case ReportPartState.Failed: return "it could not be made. The log of that computer says why";
                case ReportPartState.Gone: return "the player left, or the game ended. KSP offers a report of its own when it starts again after a crash";
                default: return "nothing came in time";
            }
        }

        public static string OneLine(string text)
        {
            var line = new string((text ?? "").Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
            return line.Length > ReportRules.TextLength ? line.Substring(0, ReportRules.TextLength) : line;
        }

        /// <summary>
        /// Deletes the oldest reports in a folder. One that somebody has open stays until the next time.
        /// </summary>
        public static void KeepNewest(string folder, int count)
        {
            foreach (var old in Directory.GetFiles(folder, "report *.zip").OrderByDescending(Path.GetFileName, StringComparer.Ordinal).Skip(count))
            {
                try
                {
                    File.Delete(old);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    continue;
                }
            }
        }
    }
}
