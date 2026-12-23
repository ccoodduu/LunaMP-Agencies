using System;
using System.IO;
using System.Linq;

namespace Server.RestorePoints
{
    /// <summary>
    /// Replaces the content of the universe's folder. Only folders are renamed after the new universe is complete, and the names say how
    /// far it came, so a server that is stopped in the middle goes on at the next start. The folder itself stays, because in a container
    /// it can be a volume, and everything happens inside it, because another disk would mean to copy.
    /// </summary>
    internal static class UniverseSwap
    {
        public const string Folder = ".going-back";

        /// <summary>Throws when it did not work. Then the universe is as before.</summary>
        public static void Run(string universe, Action<string> unpack)
        {
            Finish(universe);
            var unpacking = Path.Combine(universe, Folder, "unpacking");
            try
            {
                Directory.CreateDirectory(unpacking);
                unpack(unpacking);
                Directory.Move(unpacking, Path.Combine(universe, Folder, "complete"));
            }
            catch (Exception)
            {
                Directory.Delete(Path.Combine(universe, Folder), true);
                throw;
            }

            Finish(universe);
        }

        /// <summary>Goes on with what was started, or takes it back.</summary>
        public static void Finish(string universe)
        {
            string Place(string name) => Path.Combine(universe, Folder, name);
            string complete = Place("complete"), leaving = Place("leaving"), arriving = Place("arriving");
            if (!Directory.Exists(Path.Combine(universe, Folder))) return;

            if (Directory.Exists(complete))
            {
                Directory.CreateDirectory(leaving);
                try
                {
                    MoveContent(universe, leaving);
                }
                catch (Exception)
                {
                    Directory.Move(complete, Place("refused"));
                    MoveContent(leaving, universe);
                    Directory.Delete(Path.Combine(universe, Folder), true);
                    throw;
                }

                Directory.Move(complete, arriving);
            }

            if (Directory.Exists(arriving))
            {
                MoveContent(arriving, universe);
                // The old universe goes first: alone it would mean that it has to come back.
                if (Directory.Exists(leaving)) Directory.Delete(leaving, true);
            }
            else if (Directory.Exists(leaving)) MoveContent(leaving, universe);

            Directory.Delete(Path.Combine(universe, Folder), true);
        }

        /// <summary>The folder holds a part of each universe. Nobody may play in it.</summary>
        public static bool IsHalfDone(string universe)
        {
            string arriving = Path.Combine(universe, Folder, "arriving"), leaving = Path.Combine(universe, Folder, "leaving");
            return Directory.Exists(arriving) ? Directory.EnumerateFileSystemEntries(arriving).Any() : Directory.Exists(leaving);
        }

        private static void MoveContent(string from, string to)
        {
            foreach (var path in Directory.GetFileSystemEntries(from).Where(p => Path.GetFileName(p) is not (Folder or UniverseArchive.Screenshots)))
            {
                var target = Path.Combine(to, Path.GetFileName(path));
                if (Directory.Exists(path)) Directory.Move(path, target);
                else File.Move(path, target);
            }
        }
    }
}
