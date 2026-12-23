using Server.Context;
using Server.System;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Server.RestorePoints
{
    /// <summary>
    /// Until when each player has played in this universe. The file is a part of the universe, so each restore point has its own copy,
    /// and the difference shows whose work would be lost by going back there.
    /// </summary>
    public static class LastPlayed
    {
        public const string FileName = "LastPlayed.txt";
        private static readonly ConcurrentDictionary<string, string> Times = new ConcurrentDictionary<string, string>();
        private static string FilePath => Path.Combine(ServerContext.UniverseDirectory, FileName);

        public static void Load()
        {
            if (!File.Exists(FilePath)) return;
            foreach (var player in Parse(FileHandler.ReadFileText(FilePath))) Times[player.Key] = player.Value;
        }

        public static void Now(params string[] players)
        {
            foreach (var player in players) Times[player] = DateTime.UtcNow.ToString("O");
        }

        /// <summary>Those who are in the game play until now.</summary>
        public static void Backup()
        {
            Now(QuicksaveSystem.Players);
            if (!Times.IsEmpty) FileHandler.WriteToFile(FilePath, Write(Times));
        }

        /// <summary>Who has played in the present universe after the point, or in another past than that of the point.</summary>
        public static string[] Since(string textOfPoint) => Since(Times, Parse(textOfPoint));

        internal static string[] Since(IEnumerable<KeyValuePair<string, string>> present, IReadOnlyDictionary<string, string> point) =>
            present.Where(p => !point.TryGetValue(p.Key, out var then) || then != p.Value).Select(p => p.Key).OrderBy(n => n, StringComparer.Ordinal).ToArray();

        internal static string Write(IEnumerable<KeyValuePair<string, string>> times) =>
            string.Concat(times.OrderBy(t => t.Key, StringComparer.Ordinal).Select(t => $"{t.Value} {t.Key}{Environment.NewLine}"));

        internal static IReadOnlyDictionary<string, string> Parse(string text) => (text ?? "").Split('\n').Select(l => l.Trim().Split(' ', 2))
            .Where(l => l.Length == 2).GroupBy(l => l[1]).ToDictionary(g => g.Key, g => g.Last()[0]);
    }
}
