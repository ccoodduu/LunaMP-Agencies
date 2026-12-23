using LmpCommon.Aboard;
using LmpCommon.Locks;
using LmpCommon.Message.Data.Aboard;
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
    /// Remembers which player was which kerbal last, also when the server restarts, so that a player who comes back is the same kerbal.
    /// A player who only tries another kerbal aboard, with the camera key, does not take it from the player who left as that kerbal.
    /// </summary>
    public static class AvatarMemorySystem
    {
        private sealed record Entry(string Kerbal, string Player);

        private static readonly object Gate = new object();
        private static readonly AvatarMemory Memory = new AvatarMemory();
        private static string _saved;

        public static string FilePath => Path.Combine(ServerContext.UniverseDirectory, "Avatars.json");

        public static void Load()
        {
            lock (Gate)
            {
                Memory.Clear();
                _saved = null;
                if (!File.Exists(FilePath)) return;
                try
                {
                    foreach (var entry in JsonConvert.DeserializeObject<Entry[]>(File.ReadAllText(FilePath)))
                        Memory.Remember(entry.Kerbal, entry.Player);
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Cannot read {FilePath}, so players may come back as another kerbal: {e.Message}");
                    Memory.Clear();
                }
            }
        }

        /// <summary>
        /// With the kerbals that somebody is now, because a crash of the server gives nobody the time to leave.
        /// </summary>
        public static void Backup()
        {
            lock (Gate)
            {
                var all = new AvatarMemory();
                foreach (var last in Memory.All) all.Remember(last.Key, last.Value);
                foreach (var now in LockSystem.LockQuery.GetAllLocks().Where(l => l.Type == LockType.Avatar)) all.Remember(now.KerbalName, now.PlayerName);

                var text = JsonConvert.SerializeObject(all.All.Select(p => new Entry(p.Key, p.Value)), Formatting.Indented);
                if (text == _saved) return;
                AgencyVesselMap.AtomicWrite(FilePath, text);
                _saved = text;
            }
        }

        /// <summary>
        /// The player stops being the kerbal: it left the vessel, the scene or the server.
        /// </summary>
        public static void Remember(string kerbal, string player)
        {
            lock (Gate)
            {
                Memory.Remember(kerbal, player);
                MessageQueuer.SendToAllClients<AboardSrvMsg>(ToMessage(new KeyValuePair<string, string>(kerbal, player)));
            }
        }

        public static void SendAll(ClientStructure client)
        {
            lock (Gate) MessageQueuer.SendToClient<AboardSrvMsg>(client, ToMessage(Memory.All.ToArray()));
        }

        private static AboardMemoryMsgData ToMessage(params KeyValuePair<string, string>[] entries)
        {
            var data = ServerContext.ServerMessageFactory.CreateNewMessageData<AboardMemoryMsgData>();
            data.Kerbals = entries.Select(e => e.Key).ToArray();
            data.Players = entries.Select(e => e.Value).ToArray();
            return data;
        }
    }
}
