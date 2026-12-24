using ByteSizeLib;
using LmpCommon.Quicksave;
using Server.Agency;
using Server.Context;
using Server.Log;
using Server.Settings.Structures;
using Server.System;
using Server.Utilities;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Server.RestorePoints
{
    /// <summary>
    /// Makes restore points while the server runs, and goes back to one with a restart. See docs/design/restore-points.md.
    /// </summary>
    public static class RestorePointSystem
    {
        public static string Folder => Path.Combine(ServerContext.DataDirectory, "RestorePoints");
        /// <summary>Names the point that the next start goes back to. A file, because the stores can only be filled once in a process.</summary>
        private static string OrderFile => Path.Combine(Folder, "GoBackTo.txt");
        private static string InfoFile => Path.Combine(ServerContext.UniverseDirectory, PointInfo.FileName);

        /// <summary>A time that is further away than this from that of the server belongs to a player in another time, or is wrong.</summary>
        internal const double MaxSecondsOff = 10;

        private static readonly object SaveLock = new object();
        private static IReadOnlyList<RestorePoint> _lastList;

        #region While the server runs

        /// <summary>A point every 15 minutes while somebody plays, and one when the last player has left.</summary>
        public static async Task RunAsync(CancellationToken token)
        {
            var last = DateTime.UtcNow;
            var played = false;
            while (ServerContext.ServerRunning)
            {
                try
                {
                    await Task.Delay(1000, token);
                }
                catch (TaskCanceledException)
                {
                    break;
                }

                // Nobody has left by choice when the server ends.
                if (MainServer.IsEnding) break;
                var playing = ServerContext.PlayerCount > 0;
                if (playing && !played) last = DateTime.UtcNow;
                if (played && Interval > TimeSpan.Zero && (!playing || DateTime.UtcNow - last >= Interval))
                {
                    Save(RestorePoint.Auto);
                    last = DateTime.UtcNow;
                }

                played = playing;
            }
        }

        private static TimeSpan Interval => TimeSpan.FromMinutes(IntervalSettings.SettingsStore.RestorePointMinutesInterval);

        /// <summary>Saves the present. Returns null, and says why, when that is not possible.</summary>
        /// <param name="about">What the server cannot know, or null</param>
        /// <param name="launching">The player whose launch this is for, or null. It is no use with anything of that launch in it.</param>
        internal static RestorePoint Save(string reason, string name = null, RestorePoint keep = null, PointInfo about = null, string launching = null)
        {
            LaunchesUnderWay.Wait(launching);
            about ??= new PointInfo { MadeBy = "server", UniversalTime = double.NaN };
            var time = about.UniversalTime;
            return Save(reason, name, keep, write =>
            {
                // This file has a lock of its own, and some take the other one inside of it. So it is read before, not together with the rest.
                byte[] launchSites = null;
                lock (AgencyLaunchSiteStore.MutationLock)
                    if (File.Exists(AgencyLaunchSiteStore.MapFilePath)) launchSites = File.ReadAllBytes(AgencyLaunchSiteStore.MapFilePath);

                BackupSystem.RunBackup(() =>
                {
                    lock (AgencyStore.BackupLock)
                    {
                        about.UniversalTime = TimeInTheAir() ?? (double.IsNaN(time) ? TimeSystem.UniversalTime : time);
                        about.Vessels = VesselStoreSystem.CurrentVessels.Count;
                        write(about, file => file == AgencyLaunchSiteStore.MapFilePath ? launchSites : FileHandler.ReadFileIfExists(file));
                        if (launching != null && !LaunchesUnderWay.IsBefore(launching)) throw new InvalidOperationException("it would have half a launch in it");
                    }
                });
            });
        }

        /// <summary>
        /// The server has every vessel as it was up to some seconds ago, or longer when the clock of a game is late. A vessel in orbit goes
        /// on from there to any other time, but one in the air would fall without its engine and wings. So the point gets the time of the
        /// vessel that somebody flies in the air, as it is in the save. Of several it is the earliest: before its own time a falling
        /// vessel is higher, and after it perhaps below the ground.
        /// </summary>
        private static double? TimeInTheAir()
        {
            var now = TimeSystem.UniversalTime;
            var times = LockSystem.LockQuery.GetAllControlLocks()
                .Select(l => VesselStoreSystem.CurrentVessels.TryGetValue(l.VesselId, out var vessel) ? vessel : null)
                .Where(v => v?.Fields.GetSingle("sit")?.Value is "FLYING" or "SUB_ORBITAL")
                .Select(v => double.TryParse(v.Orbit.GetSingle("EPH")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var time) ? time : double.NaN)
                .Where(t => Math.Abs(t - now) < MaxSecondsOff).ToArray();
            return times.Length > 0 ? times.Min() : null;
        }

        private static RestorePoint Save(string reason, string name, RestorePoint keep, Action<Action<PointInfo, Func<string, byte[]>>> whileNothingChanges)
        {
            lock (SaveLock)
            {
                var temporary = Path.Combine(Folder, "unfinished.tmp");
                try
                {
                    Directory.CreateDirectory(Folder);
                    var complete = false;
                    for (var attempt = 0; attempt < 3 && !complete; attempt++)
                        whileNothingChanges((info, read) => complete = UniverseArchive.Write(temporary, ServerContext.UniverseDirectory, info, read));

                    var time = DateTime.Now;
                    while (All().Any(p => p.Time.ToString("s") == time.ToString("s"))) time = time.AddSeconds(1);
                    var file = RestorePoint.FileName(time, reason, name);
                    File.Move(temporary, Path.Combine(Folder, file));
                    var point = RestorePoint.FromFile(file, time);
                    LunaLog.Normal($"Restore point {point.Label} saved, {Size(point)}");
                    DeleteExpired(point, keep);
                    return point;
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Could not save a restore point: {e.Message}");
                    try { File.Delete(temporary); } catch (Exception) { /* the next one overwrites it */ }
                    return null;
                }
            }
        }

        private static void DeleteExpired(params RestorePoint[] keep)
        {
            foreach (var old in RestorePoint.Expired(All(), DateTime.Now).Where(p => keep.All(k => k?.File != p.File)))
            {
                try { File.Delete(Path.Combine(Folder, old.File)); }
                catch (Exception e) { LunaLog.Warning($"Could not delete the old restore point {old.File}: {e.Message}"); }
            }
        }

        /// <summary>Newest first.</summary>
        public static IReadOnlyList<RestorePoint> All() => !Directory.Exists(Folder) ? Array.Empty<RestorePoint>()
            : new DirectoryInfo(Folder).GetFiles("*" + RestorePoint.Extension).Select(f => RestorePoint.FromFile(f.Name, f.LastWriteTime))
                .OrderByDescending(p => p.Time).ToArray();

        public static IEnumerable<string> Describe()
        {
            _lastList = All();
            return Describe(_lastList);
        }

        private static IEnumerable<string> Describe(IReadOnlyList<RestorePoint> list)
        {
            if (list.Count == 0) yield return $"There are no restore points yet in {Folder}";
            for (var i = 0; i < list.Count; i++)
            {
                var info = UniverseArchive.ReadInfo(Path.Combine(Folder, list[i].File));
                yield return $"{i + 1,4}  {When(list[i].Time),-16}  {list[i].Label}  "
                             + (info == null ? $"cannot be read, {Size(list[i])}" : $"{info.Vessels} vessels, {KerbinTime(info.UniversalTime)}, {Size(list[i])}");
            }
        }

        private static string When(DateTime time) => (time.Date == DateTime.Today ? "today " : time.Date == DateTime.Today.AddDays(-1) ? "yesterday " : $"{time:yyyy-MM-dd} ")
                                                     + time.ToString("HH:mm", CultureInfo.InvariantCulture);

        private static string KerbinTime(double seconds) => $"year {Math.Floor(seconds / (426 * 21600)) + 1:0}, day {Math.Floor(seconds / 21600) % 426 + 1:0}";

        private static string Size(RestorePoint point) => ByteSize.FromBytes(new FileInfo(Path.Combine(Folder, point.File)).Length).ToString("0.0", CultureInfo.InvariantCulture);

        /// <summary>The numbers are those of the list that the host has seen. New points do not move them.</summary>
        public static RestorePoint Find(string wanted) => RestorePoint.Find(_lastList ?? All(), wanted) ?? RestorePoint.Find(All(), wanted);

        /// <summary>The point before a launch, or null when there is none</summary>
        public static RestorePoint BeforeLaunch(string player, int launch) =>
            All().FirstOrDefault(p => p.IsLaunch && p.Player == player && LaunchNumber(p) == launch);

        public static int LaunchNumber(RestorePoint point) => UniverseArchive.ReadInfo(Path.Combine(Folder, point.File))?.Launch ?? 0;

        /// <summary>How long the universe has gone on since this point</summary>
        public static TimeSpan Age(RestorePoint point) => point.Age(DateTime.Now, _origin, SinceStart.Elapsed);

        /// <summary>Whose work would be lost by going back to this point</summary>
        public static string[] PlayedSince(RestorePoint point) => LastPlayed.Since(UniverseArchive.ReadText(Path.Combine(Folder, point.File), LastPlayed.FileName));

        /// <summary>Saves the present, sends everybody away and restarts with the old universe.</summary>
        /// <param name="present">What the point of the present is called, which decides how long it stays</param>
        public static bool GoBack(RestorePoint point, string present = RestorePoint.BeforeGoingBack)
        {
            if (!Supervisor.IsPresent)
            {
                LunaLog.Error("This server cannot restart itself, because it runs in a debugger.");
                return false;
            }

            if (!Order(point, () => Save(present, keep: point), QuicksaveSystem.PlayersToBringBack)) return false;
            QuicksaveSystem.AnnounceGoingBack(point);
            // Time to resend a lost packet, before the connection ends
            Thread.Sleep(500);
            _ = MainServer.RestartAsync($"{GoBackInfo.Farewell}{When(point.Time)} {point.Label}");
            return true;
        }

        /// <summary>The first line of the order is the file, the others are the players who come along.</summary>
        private static bool Order(RestorePoint point, Func<RestorePoint> savePresent, params string[] players)
        {
            var problem = UniverseArchive.Problem(Path.Combine(Folder, point.File));
            if (problem != null)
            {
                LunaLog.Error($"Cannot go back to {point.File}: {problem}. Nothing has changed. Take another point.");
                return false;
            }

            if (savePresent() == null)
            {
                LunaLog.Error("Not going back, because the present could not be saved first.");
                return false;
            }

            try
            {
                // Half an order would count at the next start, so it only gets its name when it is complete.
                File.WriteAllLines(OrderFile + ".tmp", players.Prepend(point.File));
                File.Move(OrderFile + ".tmp", OrderFile, true);
                return true;
            }
            catch (Exception e)
            {
                LunaLog.Error($"Not going back, because {OrderFile} cannot be written: {e.Message}");
                return false;
            }
        }

        #endregion

        #region At the start, before anything is loaded

        /// <summary>
        /// Goes back when the last run or the host's command line asked for it. The present universe stays when the point cannot be used.
        /// </summary>
        public static void GoBackIfOrdered(string wanted)
        {
            var universe = ServerContext.UniverseDirectory;
            if (!TakeFolder() && wanted != null)
                throw new HandledException("The server is already running with this folder. Type /goback in its window, or stop it first.");

            try
            {
                UniverseSwap.Finish(universe);
                if (wanted != null)
                {
                    var point = Find(wanted);
                    if (point == null) LunaLog.Error($"There is no restore point '{wanted}'. --list-points shows all.");
                    else Order(point, () => Directory.Exists(universe) ? SaveFolder(RestorePoint.BeforeGoingBack, point) : point);
                }

                if (!File.Exists(OrderFile)) return;
                var order = File.ReadAllLines(OrderFile);
                var zip = Path.Combine(Folder, Path.GetFileName(order[0].Trim()));
                LunaLog.Normal($"Going back to {Path.GetFileName(zip)}");
                var problem = UniverseArchive.Problem(zip);
                if (problem != null) throw new InvalidDataException(problem);
                UniverseSwap.Run(universe, folder => UniverseArchive.Unpack(zip, folder));
                _origin = RestorePoint.FromFile(Path.GetFileName(zip), File.GetLastWriteTime(zip));
                SinceStart.Start();
                _players = order.Skip(1).Where(p => p != "").ToArray();
            }
            catch (Exception e)
            {
                if (UniverseSwap.IsHalfDone(universe))
                    throw new IOException($"Going back stopped in the middle: {e.Message} Close all programs that use the folder {universe} and start the server again.", e);
                LunaLog.Error($"Could not go back, the universe is as before: {e.Message}");
            }

            File.Delete(OrderFile);
        }

        private static FileStream _folderLock;

        /// <summary>A file that only one server can have open. False when another one has it.</summary>
        private static bool TakeFolder()
        {
            try
            {
                _folderLock = new FileStream(Path.Combine(ServerContext.DataDirectory, "server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>This start went back.</summary>
        public static bool IsAtPoint => _origin != null;
        private static RestorePoint _origin;
        private static readonly Stopwatch SinceStart = new Stopwatch();
        private static string[] _players = Array.Empty<string>();

        /// <summary>A point of what this start finds. None when it is what a point has already.</summary>
        public static void SaveAtStart()
        {
            if (IsAtPoint) return;
            var newest = All().FirstOrDefault();
            if (Interval <= TimeSpan.Zero || !TimeSystem.HasSavedTime) return;
            if (newest == null || !UniverseArchive.IsSame(Path.Combine(Folder, newest.File), ServerContext.UniverseDirectory)) SaveFolder(RestorePoint.Start);
        }

        public static void SaveBeforeUpdate() => SaveFolder(RestorePoint.BeforeUpdate);

        private static RestorePoint SaveFolder(string reason, RestorePoint keep = null) => Save(reason, null, keep, write => write(new PointInfo
        {
            UniversalTime = SavedTime(),
            MadeBy = "server",
            Vessels = Directory.Exists(VesselStoreSystem.VesselsPath) ? Directory.GetFiles(VesselStoreSystem.VesselsPath, "*" + VesselStoreSystem.VesselFileFormat).Length : 0
        }, File.ReadAllBytes));

        /// <summary>Also of a damaged universe there must be a point, or nobody could go back from it.</summary>
        private static double SavedTime()
        {
            try { return ReadInfo()?.UniversalTime ?? TimeSystem.SavedUniversalTime(); }
            catch (Exception) { return 0; }
        }

        private static PointInfo ReadInfo() => File.Exists(InfoFile) ? PointInfo.Parse(File.ReadAllText(InfoFile)) : null;

        /// <summary>
        /// The clock runs with the real one, also while the server is off. After going back it has to go on where the point is.
        /// </summary>
        public static void ContinueAtPoint()
        {
            var info = ReadInfo();
            if (info != null)
            {
                TimeSystem.SetUniversalTime(info.UniversalTime);
                LunaLog.Normal($"The universe goes on in {KerbinTime(info.UniversalTime)}");
                if (_players.Length > 0) QuicksaveSystem.WaitFor(_players, info.Places, info.UniversalTime);
            }

            File.Delete(InfoFile);
        }

        /// <summary>For a host whose server does not start any more.</summary>
        public static void PrintList()
        {
            foreach (var line in Describe(All())) Console.WriteLine(line);
        }

        #endregion
    }
}
