using LmpCommon.Logbook;
using LmpCommon.Message.Data.Logbook;
using LmpCommon.Message.Server;
using Newtonsoft.Json;
using Server.Agency;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Server.System
{
    /// <summary>
    /// What happened in this universe, see docs/design/goals-and-log.md. <see cref="MissionWatcher"/> finds the entries.
    /// </summary>
    public static class MissionLogSystem
    {
        public const int MaxEntries = 1000;
        private const int EntriesForAPlayer = 200;

        private class Document
        {
            public List<MissionLogEntry> Entries = new List<MissionLogEntry>();
            /// <summary>Old entries are dropped, but what was first stays first</summary>
            public HashSet<string> LandedOn = new HashSet<string>();
            public int HeightKm;
            public int SpeedMs;
        }

        private static readonly object Lock = new object();
        private static Document _document = new Document();
        private static bool _changed;

        private static string FilePath => Path.Combine(ServerContext.UniverseDirectory, "MissionLog.json");

        /// <summary>
        /// Raised for every new entry, on the thread that handles the message of the player.
        /// </summary>
        public static event Action<MissionLogEntry> Added;

        public static void Load()
        {
            lock (Lock)
            {
                _document = LogbookFile.Read<Document>(FilePath);
                _changed = false;
            }
        }

        public static void Save()
        {
            lock (Lock)
            {
                if (!_changed) return;
                AgencyVesselMap.AtomicWrite(FilePath, JsonConvert.SerializeObject(_document, Formatting.Indented));
                _changed = false;
            }
        }

        public static void Add(MissionLogEntry entry)
        {
            lock (Lock)
            {
                if (entry.Kind == MissionLogKind.Landing) entry.First = _document.LandedOn.Add(entry.Body);
                Store(entry);
            }
            Tell(entry);
        }

        /// <summary>
        /// Adds a record if this height or speed is one. Called for every position of every vessel, so the usual answer has to be cheap.
        /// </summary>
        public static void AddRecord(double heightMeters, double speed, Func<MissionLogKind, int, MissionLogEntry> create)
        {
            List<MissionLogEntry> added;
            lock (Lock)
            {
                var height = MissionRecords.NewStep(MissionRecords.HeightsKm, _document.HeightKm, heightMeters / 1000);
                var fast = speed < MissionRecords.ImpossibleSpeed ? MissionRecords.NewStep(MissionRecords.SpeedsMs, _document.SpeedMs, speed) : 0;
                if (height == 0 && fast == 0) return;
                added = new List<MissionLogEntry>();
                if (height > 0 && create(MissionLogKind.Height, height) is MissionLogEntry high)
                {
                    _document.HeightKm = height;
                    added.Add(high);
                }
                if (fast > 0 && create(MissionLogKind.Speed, fast) is MissionLogEntry quick)
                {
                    _document.SpeedMs = fast;
                    added.Add(quick);
                }
                added.ForEach(Store);
            }
            added.ForEach(Tell);
        }

        /// <summary>
        /// The latest entries, oldest first. With an agency, only what its members may know.
        /// </summary>
        public static MissionLogEntry[] Latest(int count, Guid? agency = null)
        {
            lock (Lock)
            {
                var entries = _document.Entries.Where(e => agency == null || MayRead(agency.Value, e)).ToArray();
                return entries.Skip(entries.Length - count).ToArray();
            }
        }

        /// <summary>
        /// Where craft are hidden, the log must not tell about them.
        /// </summary>
        public static bool MayRead(Guid agency, MissionLogEntry entry) => !AgencyVisibilityStore.Enabled || entry.Agency == agency;

        private static void Store(MissionLogEntry entry)
        {
            _document.Entries.Add(entry);
            if (_document.Entries.Count > MaxEntries) _document.Entries.RemoveAt(0);
            _changed = true;
        }

        private static void Tell(MissionLogEntry entry)
        {
            LunaLog.Normal($"Mission log: {entry.Describe(new MissionLogText())}");
            Added?.Invoke(entry);
            foreach (var client in ClientRetriever.GetAuthenticatedClients().Where(c => MayRead(c.AgencyId, entry))) SendTo(client, false, entry);
        }

        /// <summary>
        /// The answer to a player who starts to play.
        /// </summary>
        public static void SendTo(ClientStructure client) => SendTo(client, true, Latest(EntriesForAPlayer, client.AgencyId));

        private static void SendTo(ClientStructure client, bool fromStart, params MissionLogEntry[] entries)
        {
            var message = ServerContext.ServerMessageFactory.CreateNewMessageData<LogbookEntriesMsgData>();
            message.FromStart = fromStart;
            message.Entries = entries;
            MessageQueuer.SendToClient<LogbookSrvMsg>(client, message);
        }
    }

    public static class LogbookFile
    {
        /// <summary>
        /// A damaged file is put aside: a note is not worth a server that does not start.
        /// </summary>
        public static T Read<T>(string path) where T : new()
        {
            if (!File.Exists(path)) return new T();
            try
            {
                var read = JsonConvert.DeserializeObject<T>(File.ReadAllText(path));
                if (read != null) return read;
            }
            catch (JsonException) { }

            LunaLog.Error($"{Path.GetFileName(path)} cannot be read. It is now {Path.GetFileName(path)}.broken, and the server starts with an empty one");
            File.Move(path, path + ".broken", true);
            return new T();
        }
    }
}
