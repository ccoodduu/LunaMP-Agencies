using LmpCommon.Quicksave;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace Server.RestorePoints
{
    /// <summary>
    /// The zip of a restore point: the folder Universe as it is, so a host can also copy it back by hand, with one more file about the point.
    /// </summary>
    internal static class UniverseArchive
    {
        /// <summary>Left out, and not touched when going back</summary>
        public const string Screenshots = "Screenshots";
        private const string Root = "Universe/";

        /// <summary>
        /// Writes the zip. The reader returns null for a file that is gone since the folder was listed; then the answer is false, because
        /// somebody changed the universe meanwhile.
        /// </summary>
        public static bool Write(string zip, string universe, PointInfo info, Func<string, byte[]> read)
        {
            var complete = true;
            var names = new List<string>();
            using var archive = new ZipArchive(new FileStream(zip, FileMode.Create, FileAccess.Write, FileShare.None), ZipArchiveMode.Create);
            foreach (var folder in Folders(universe).Where(f => !Directory.EnumerateFileSystemEntries(f).Any()))
                archive.CreateEntry(EntryName(universe, folder) + "/");
            foreach (var file in Files(universe))
            {
                var written = File.GetLastWriteTime(file);
                var data = read(file);
                complete &= data != null;
                if (data == null) continue;
                names.Add(EntryName(universe, file));
                Add(archive, names.Last(), written, data);
            }

            info.Names = Checksum(names);
            Add(archive, Root + PointInfo.FileName, DateTime.Now, Encoding.UTF8.GetBytes(info.ToString()));
            return complete;
        }

        private static void Add(ZipArchive archive, string name, DateTime written, byte[] data)
        {
            var entry = archive.CreateEntry(name, CompressionLevel.Fastest);
            entry.LastWriteTime = written.Year < 1980 ? new DateTime(1980, 1, 1) : written;
            using var stream = entry.Open();
            stream.Write(data);
        }

        public static PointInfo ReadInfo(string zip) => ReadText(zip, PointInfo.FileName) is { } text ? PointInfo.Parse(text) : null;

        /// <summary>A file at the top of the universe, or null when it is not there or cannot be read.</summary>
        public static string ReadText(string zip, string file)
        {
            try
            {
                using var archive = ZipFile.OpenRead(zip);
                using var reader = new StreamReader(archive.GetEntry(Root + file)!.Open());
                return reader.ReadToEnd();
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Reads everything and returns what is wrong, or null.</summary>
        public static string Problem(string zip)
        {
            try
            {
                using var archive = ZipFile.OpenRead(zip);
                if (archive.GetEntry(Root + "StartTime.txt") == null && archive.GetEntry(Root + PointInfo.FileName) == null)
                    return "there is no universe in it";
                foreach (var entry in archive.Entries)
                {
                    Target(entry, Path.GetTempPath());
                    using var stream = entry.Open();
                    if (Checksum(stream, out var length) != entry.Crc32 || length != entry.Length) return $"{entry.FullName} is damaged";
                }

                var names = ReadInfo(zip)?.Names;
                return names == null || names == Checksum(archive.Entries.Where(e => e.Name != "" && e.FullName != Root + PointInfo.FileName).Select(e => e.FullName))
                    ? null : "the names of the files are damaged";
            }
            catch (Exception e)
            {
                return e.Message;
            }
        }

        public static void Unpack(string zip, string folder)
        {
            using var archive = ZipFile.OpenRead(zip);
            foreach (var entry in archive.Entries)
            {
                var target = Target(entry, folder);
                if (target == null) continue;
                Directory.CreateDirectory(entry.Name == "" ? target : Path.GetDirectoryName(target)!);
                if (entry.Name != "") entry.ExtractToFile(target);
            }
        }

        /// <summary>Whether the folder holds exactly what is in the zip.</summary>
        public static bool IsSame(string zip, string universe)
        {
            try
            {
                using var archive = ZipFile.OpenRead(zip);
                var saved = archive.Entries.Where(e => e.Name != "" && e.FullName != Root + PointInfo.FileName).ToDictionary(e => e.FullName);
                var files = Files(universe).ToArray();
                return files.Length == saved.Count && files.All(file => saved.TryGetValue(EntryName(universe, file), out var entry)
                                                                        && entry.Length == new FileInfo(file).Length && entry.Crc32 == Checksum(file));
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Where an entry belongs, or null. A zip can come from somebody else, so it must not write anywhere else.</summary>
        private static string Target(ZipArchiveEntry entry, string folder)
        {
            var name = entry.FullName.Replace('\\', '/');
            if (!name.StartsWith(Root, StringComparison.Ordinal) || name.Length == Root.Length) return null;
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
            var target = Path.GetFullPath(Path.Combine(root, name.Substring(Root.Length)));
            return target.StartsWith(root, StringComparison.Ordinal) ? target : throw new InvalidDataException($"{entry.FullName} does not belong into the universe");
        }

        private static IEnumerable<string> Files(string universe) => Directory.GetFiles(universe, "*", SearchOption.AllDirectories)
            .Where(f => IsSaved(universe, f) && Path.GetExtension(f) != ".tmp" && EntryName(universe, f) != Root + PointInfo.FileName);

        private static IEnumerable<string> Folders(string universe) => Directory.GetDirectories(universe, "*", SearchOption.AllDirectories)
            .Where(f => IsSaved(universe, f));

        private static bool IsSaved(string universe, string path)
        {
            var first = Path.GetRelativePath(universe, path).Split(Path.DirectorySeparatorChar)[0];
            return first != Screenshots && first != UniverseSwap.Folder;
        }

        private static string EntryName(string universe, string path) => Root + Path.GetRelativePath(universe, path).Replace('\\', '/');

        private static uint Checksum(string file)
        {
            using var stream = File.OpenRead(file);
            return Checksum(stream, out _);
        }

        private static uint Checksum(IEnumerable<string> names) => Checksum(new MemoryStream(Encoding.UTF8.GetBytes(string.Join("\n", names.OrderBy(n => n, StringComparer.Ordinal)))), out _);

        /// <summary>The CRC-32 that a zip stores for each file. .NET does not compare it when it reads one.</summary>
        internal static uint Checksum(Stream stream, out long length)
        {
            var buffer = new byte[81920];
            var crc = 0xFFFFFFFFu;
            length = 0;
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                length += read;
                for (var i = 0; i < read; i++) crc = CrcTable[(byte)(crc ^ buffer[i])] ^ (crc >> 8);
            }

            return ~crc;
        }

        private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(n =>
        {
            var c = (uint)n;
            for (var bit = 0; bit < 8; bit++) c = (c & 1) == 1 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            return c;
        }).ToArray();
    }

    /// <summary>
    /// The small file about a point. While it is in the universe's folder the clock has not gone on since the point, see
    /// <see cref="RestorePointSystem.ContinueAtPoint"/>.
    /// </summary>
    internal class PointInfo
    {
        public const string FileName = "RestorePoint.txt";
        public double UniversalTime;
        public string MadeBy = "";
        public int Vessels;
        /// <summary>The number that the game gave to the launch that this point is for, or 0</summary>
        public int Launch;
        /// <summary>A zip has a checksum for the content of each file, but not for their names.</summary>
        public uint? Names;
        /// <summary>Where the players were. Only a quicksave knows.</summary>
        public IReadOnlyDictionary<string, PlayerPlace> Places = new Dictionary<string, PlayerPlace>();

        public override string ToString() => string.Join(Environment.NewLine,
            "#The server made this restore point. When it starts with this folder it takes the time from here and deletes this file.",
            $"UniversalTime = {UniversalTime.ToString("R", CultureInfo.InvariantCulture)}",
            $"MadeBy = {MadeBy}",
            $"Vessels = {Vessels}",
            $"Launch = {Launch}",
            $"Names = {Names}") + Environment.NewLine + string.Concat(Places.Select(p => $"{PlaceOf}{p.Key} = {p.Value}{Environment.NewLine}"));

        private const string PlaceOf = "Place.";

        /// <summary>Null without a usable time.</summary>
        public static PointInfo Parse(string text)
        {
            var values = text.Split('\n').Select(l => l.Split('=', 2)).Where(p => p.Length == 2)
                .GroupBy(p => p[0].Trim()).ToDictionary(g => g.Key, g => g.Last()[1].Trim());
            if (!values.TryGetValue("UniversalTime", out var time) || !double.TryParse(time, NumberStyles.Float, CultureInfo.InvariantCulture, out var ut)
                || !double.IsFinite(ut) || ut < 0) return null;
            values.TryGetValue("MadeBy", out var madeBy);
            int.TryParse(values.GetValueOrDefault("Vessels"), NumberStyles.None, CultureInfo.InvariantCulture, out var vessels);
            int.TryParse(values.GetValueOrDefault("Launch"), NumberStyles.None, CultureInfo.InvariantCulture, out var launch);
            return new PointInfo
            {
                UniversalTime = ut, MadeBy = madeBy ?? "", Vessels = vessels, Launch = launch,
                Names = uint.TryParse(values.GetValueOrDefault("Names"), NumberStyles.None, CultureInfo.InvariantCulture, out var names) ? names : null,
                Places = values.Where(v => v.Key.StartsWith(PlaceOf, StringComparison.Ordinal)).Select(v => (Player: v.Key.Substring(PlaceOf.Length), Place: PlayerPlace.Parse(v.Value)))
                    .Where(p => p.Place != null).ToDictionary(p => p.Player, p => p.Place)
            };
        }
    }
}
