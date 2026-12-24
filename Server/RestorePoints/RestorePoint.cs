using LmpCommon.Quicksave;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Server.RestorePoints
{
    /// <summary>
    /// A saved state of the universe. Everything the server must know to list and thin out the points is in the name of the file:
    /// "2026-12-23 20-15-00 (auto).zip" or "... (quicksave by Anna).zip" made by the server, or "2026-12-23 20-15-00 before the Mun.zip" with a name that the host chose.
    /// </summary>
    public class RestorePoint
    {
        public const string Auto = "auto", Start = "start", BeforeGoingBack = "before going back", BeforeReverting = "before reverting", BeforeUpdate = "before update", Quicksave = "quicksave by ";
        private const string Launch = "launch of ";
        private const int KeepQuicksaves = 5;
        public const string Extension = ".zip";
        private const string TimeFormat = "yyyy-MM-dd HH-mm-ss";
        private static readonly Regex FileFormat = new Regex(@"^(\d{4}-\d\d-\d\d \d\d-\d\d-\d\d) (?:\((.+)\)|(.+))$");
        private static readonly TimeSpan KeepAll = TimeSpan.FromHours(2), KeepHourly = TimeSpan.FromDays(1), KeepDaily = TimeSpan.FromDays(30);
        private static readonly TimeSpan KeepBeforeGoingBack = TimeSpan.FromDays(7), KeepLaunches = TimeSpan.FromDays(1);

        public string File { get; }
        /// <summary>Local time, as the host reads it on the clock</summary>
        public DateTime Time { get; }
        /// <summary>Why the server made it, or null</summary>
        public string Reason { get; }
        /// <summary>What the host called it, or null</summary>
        public string Name { get; }
        public bool IsQuicksave => Reason != null && Reason.StartsWith(Quicksave, StringComparison.Ordinal);
        public bool IsLaunch => Reason != null && Reason.StartsWith(Launch, StringComparison.Ordinal);
        /// <summary>Who made a quicksave or launched. Names of players have no spaces.</summary>
        public string Player => IsQuicksave || IsLaunch ? Reason.Substring(Reason.LastIndexOf(' ') + 1) : null;
        public string Label => Name ?? $"({Reason})";

        /// <summary>How long the universe has gone on since this point. The time of an older one says nothing after going back.</summary>
        /// <param name="origin">The point that the server went back to when it started, or null</param>
        public TimeSpan Age(DateTime now, RestorePoint origin, TimeSpan sinceStart) =>
            origin == null || Time > origin.Time ? now - Time : origin.Time - Time + sinceStart;

        private RestorePoint(string file, DateTime time, string reason, string name)
        {
            File = file;
            Time = time;
            Reason = reason;
            Name = name;
        }

        /// <summary>A zip whose name says nothing belongs to the host, like one with a name, and has the time of the file.</summary>
        public static RestorePoint FromFile(string file, DateTime written)
        {
            var name = Path.GetFileNameWithoutExtension(file);
            var match = FileFormat.Match(name);
            return match.Success && DateTime.TryParseExact(match.Groups[1].Value, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
                ? new RestorePoint(file, time, match.Groups[2].Success ? match.Groups[2].Value : null, match.Groups[3].Success ? match.Groups[3].Value : null)
                : new RestorePoint(file, written, null, name);
        }

        public static string LaunchOf(string craft, string player) => $"{Launch}{(CleanName(craft) is { Length: > 0 } name ? name : "a craft")} by {player}";

        public static string FileName(DateTime time, string reason, string name) =>
            $"{time.ToString(TimeFormat, CultureInfo.InvariantCulture)} {(string.IsNullOrEmpty(name) ? $"({reason})" : name)}{Extension}";

        /// <summary>What remains of a name when it has to be part of a file name on every system. Empty when nothing useful is left.</summary>
        public static string CleanName(string name)
        {
            var clean = Regex.Replace(name ?? "", @"[\p{C}<>:""/\\|?*()]", " ");
            clean = Regex.Replace(clean, @"\s+", " ").Trim(' ', '.');
            clean = clean.Length > 50 ? clean.Substring(0, 50).Trim(' ', '.') : clean;
            return clean.Any(char.IsLetter) ? clean : "";
        }

        /// <summary>
        /// The points that are not needed any more. Of those that the server made, all of the last two hours stay, then the last one of each
        /// hour for a day, and the last one of each day for a month: the end of an evening is what somebody wants back.
        /// Of the quicksaves only the last ones stay. What somebody left by going back stays for a week, because a player who was not
        /// there may miss it only the next time they all meet. A revert happens often and only with everybody there, so that stays for two hours.
        /// Of the launches only those that the game of the player remembers are of use.
        /// </summary>
        public static IEnumerable<RestorePoint> Expired(IEnumerable<RestorePoint> points, DateTime now)
        {
            var byServer = points.Where(p => p.Reason != null).OrderByDescending(p => p.Time).ToArray();
            var made = byServer.Where(p => !p.IsQuicksave && !p.IsLaunch && p.Reason != BeforeGoingBack && p.Reason != BeforeReverting).ToArray();
            var lastOfHour = made.GroupBy(p => p.Time.Date.AddHours(p.Time.Hour)).Select(g => g.First()).ToHashSet();
            var lastOfDay = made.GroupBy(p => p.Time.Date).Select(g => g.First()).ToHashSet();
            var lastLaunches = byServer.Where(p => p.IsLaunch && now - p.Time <= KeepLaunches).GroupBy(p => p.Player).SelectMany(g => g.Take(GoBackInfo.KnownLaunches)).ToHashSet();
            return byServer.Where(p => p.IsQuicksave).Skip(KeepQuicksaves)
                .Concat(byServer.Where(p => p.Reason == BeforeGoingBack && now - p.Time > KeepBeforeGoingBack || p.Reason == BeforeReverting && now - p.Time > KeepAll))
                .Concat(byServer.Where(p => p.IsLaunch && !lastLaunches.Contains(p))).Concat(made.Where(p => now - p.Time > KeepAll
                                   && !(lastOfHour.Contains(p) && now - p.Time <= KeepHourly)
                                   && !(lastOfDay.Contains(p) && now - p.Time <= KeepDaily))).ToArray();
        }

        /// <summary>By the number in the list, which starts at 1, or by name or file name. Of two with the same name the newer one.</summary>
        public static RestorePoint Find(IReadOnlyList<RestorePoint> list, string wanted)
        {
            wanted = (wanted ?? "").Trim().Trim('"');
            if (int.TryParse(wanted, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                return number >= 1 && number <= list.Count ? list[number - 1] : null;
            return list.FirstOrDefault(p => Same(p.Name, wanted) || Same(p.File, wanted) || Same(Path.GetFileNameWithoutExtension(p.File), wanted));
        }

        private static bool Same(string one, string other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);
    }
}
