using LmpCommon.Enums;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml.Linq;

namespace LmpCommon.Hosting
{
    /// <summary>
    /// What a server that runs in a folder says about itself.
    /// </summary>
    public sealed class RunningServer
    {
        /// <summary>The KSP folder whose game started it, or empty.</summary>
        public string Game = "";
        /// <summary>The number that the game gave this start, or empty.</summary>
        public string Start = "";
        public int Port;
        public bool Ready;
    }

    /// <summary>
    /// The folder with the settings and the universe of a server, as the server and a game on the same computer see it, see
    /// docs/design/host-from-game.md
    /// </summary>
    public sealed class ServerFolder
    {
        /// <summary>The game tells the server which one it is through these. A supervisor passes them on to the next server.</summary>
        public const string GameVariable = "LMP_STARTED_BY", StartVariable = "LMP_START";

        public const string Program = "Server.exe";
        private readonly string _running;

        public ServerFolder(string path)
        {
            Location = path;
            _running = Path.Combine(path, "Running");
        }

        public string Location { get; }
        public string ProgramPath => Path.Combine(Location, Program);
        public bool HasProgram => File.Exists(ProgramPath);

        /// <summary>The build of the server, see AgenciesBuild. 0 when its zip did not say it yet.</summary>
        public int Build
        {
            get
            {
                try
                {
                    return int.TryParse(File.ReadAllText(Path.Combine(Location, "Updater", "build.txt")).Trim(), out var build) ? build : 0;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    return 0;
                }
            }
        }

        private string LockPath => Path.Combine(_running, "lock");
        private string StatePath => Path.Combine(_running, "server.txt");
        private string ConfigPath => Path.Combine(Location, "Config");
        private string GeneralSettingsPath => Path.Combine(ConfigPath, "GeneralSettings.xml");
        private string StopPath(string start) => Path.Combine(_running, "stop-" + start);

        #region The server

        /// <summary>
        /// Two servers would write over each other's universe. The system lets go of the lock when the process ends, however it ends.
        /// </summary>
        /// <exception cref="IOException">Nothing can be written here.</exception>
        /// <exception cref="UnauthorizedAccessException">Nothing can be written here.</exception>
        public bool TryTake(out FileStream held)
        {
            Directory.CreateDirectory(_running);
            // Below, a folder that cannot be written to would look like one that another server holds.
            new FileStream(Path.Combine(_running, "test-" + Guid.NewGuid().ToString("N")), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1,
                FileOptions.DeleteOnClose).Dispose();
            // A game that looks whether a server runs has the file open for a moment.
            for (var tries = 0; ; tries++)
            {
                try
                {
                    held = new FileStream(LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                    ForgetTheServerBefore();
                    return true;
                }
                catch (IOException) when (tries < 10)
                {
                    Thread.Sleep(100);
                }
                catch (IOException)
                {
                    held = null;
                    return false;
                }
            }
        }

        /// <summary>Until the new server says something, a game would read that the server is ready, and join too early.</summary>
        private void ForgetTheServerBefore()
        {
            try { File.Delete(StatePath); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        /// <summary>
        /// Writes into the file that is there, because a game may be reading it. Whether the server is ready comes last, so a game that reads
        /// half of it waits.
        /// </summary>
        /// <returns>False when something keeps the file, for example a virus scanner.</returns>
        public bool TryTell(RunningServer server)
        {
            for (var tries = 0; tries < 20; tries++)
            {
                try
                {
                    using (var writer = new StreamWriter(new FileStream(StatePath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)))
                        writer.Write($"game={server.Game}\nstart={server.Start}\nport={server.Port}\nready={server.Ready}\n");
                    return true;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    Thread.Sleep(100);
                }
            }

            return false;
        }

        public bool IsAskedToStop(string start) => start.Length > 0 && File.Exists(StopPath(start));

        /// <summary>Those of earlier starts, which nobody waits for any more.</summary>
        public void RemoveOldRequests(string start)
        {
            foreach (var request in Directory.GetFiles(_running, "stop-*").Where(f => f != StopPath(start))) File.Delete(request);
        }

        #endregion

        #region The game

        /// <summary>
        /// Null when no server runs here. While it is starting it may not say anything about itself yet.
        /// </summary>
        public RunningServer Find()
        {
            if (!IsTaken()) return null;

            var server = new RunningServer();
            try
            {
                using (var reader = new StreamReader(new FileStream(StatePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
                {
                    while (reader.ReadLine() is string line)
                    {
                        var value = line.Substring(line.IndexOf('=') + 1);
                        if (line.StartsWith("game=")) server.Game = value;
                        if (line.StartsWith("start=")) server.Start = value;
                        if (line.StartsWith("port=")) int.TryParse(value, out server.Port);
                        if (line.StartsWith("ready=")) bool.TryParse(value, out server.Ready);
                    }
                }
            }
            catch (IOException)
            {
                return new RunningServer();
            }

            return server;
        }

        private bool IsTaken()
        {
            try
            {
                using (new FileStream(LockPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return false;
            }
            catch (FileNotFoundException)
            {
                return false;
            }
            catch (DirectoryNotFoundException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
            catch (IOException)
            {
                return true;
            }
        }

        public void AskToStop(string start)
        {
            Directory.CreateDirectory(_running);
            File.WriteAllText(StopPath(start), "");
        }

        /// <summary>
        /// Whether nobody has played or configured anything here.
        /// </summary>
        public bool IsNew => !File.Exists(GeneralSettingsPath) && !HasUniverse;

        public bool HasUniverse => Directory.Exists(Path.Combine(Location, "Universe"));

        /// <summary>
        /// The server adds everything that is not in these files. Does nothing when the folder is not new.
        /// </summary>
        /// <param name="terrain">The host's own. Who has another one cannot join.</param>
        /// <returns>The files that it wrote, for <see cref="TakeBack"/></returns>
        public List<string> Prepare(string name, string password, TerrainQuality terrain)
        {
            var written = new List<string>();
            if (!IsNew) return written;
            try
            {
                Directory.CreateDirectory(ConfigPath);
                WriteNew(written, "MasterServerSettings", new XElement("RegisterWithMasterServer", false));
                WriteNew(written, "GeneralSettings", new XElement("ServerName", name), new XElement("Password", password),
                    new XElement("TerrainQuality", terrain));
                return written;
            }
            catch
            {
                TakeBack(written);
                throw;
            }
        }

        /// <summary>
        /// When the server did not start after all, the folder is new again and the host can choose once more.
        /// </summary>
        public static void TakeBack(IEnumerable<string> written)
        {
            foreach (var path in written)
            {
                try
                {
                    File.Delete(path);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    // A virus scanner has it. The host has to remove it.
                }
            }
        }

        /// <summary>
        /// The name appears when everything is in the file. On a full disk only a part would be.
        /// </summary>
        private void WriteNew(ICollection<string> written, string settings, params XElement[] values)
        {
            var path = Path.Combine(ConfigPath, settings + ".xml");
            if (File.Exists(path)) return;

            var part = path + ".part";
            try
            {
                using (var file = new FileStream(part, FileMode.Create))
                    new XDocument(new XElement(settings + "Definition", values)).Save(file);
                File.Move(part, path);
                written.Add(path);
            }
            finally
            {
                File.Delete(part);
            }
        }

        /// <summary>
        /// The password that players need, or empty.
        /// </summary>
        public string Password
        {
            get
            {
                try
                {
                    return XDocument.Load(GeneralSettingsPath).Root?.Element("Password")?.Value ?? "";
                }
                catch (Exception e) when (e is IOException || e is System.Xml.XmlException)
                {
                    return "";
                }
            }
        }

        /// <summary>
        /// The beginning of the last fatal error in the newest log that was written since then. After it come only details for developers.
        /// </summary>
        public List<string> FatalLines(int count, DateTime sinceUtc)
        {
            try
            {
                var log = new DirectoryInfo(Path.Combine(Location, "logs")).GetFiles("lmpserver_*.log")
                    .Where(f => f.LastWriteTimeUtc >= sinceUtc).OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
                if (log == null) return new List<string>();

                var lines = new List<string>();
                using (var reader = new StreamReader(new FileStream(log.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
                {
                    while (reader.ReadLine() is string line)
                    {
                        if (line.Contains("][Fatal]: ")) lines.Clear();
                        else if (lines.Count == 0 || lines.Count >= count) continue;
                        lines.Add(line);
                    }
                }

                return lines;
            }
            catch (IOException)
            {
                return new List<string>();
            }
        }

        #endregion
    }
}
