using LmpCommon.Markers;
using LmpCommon.Message.Data.Marker;
using LmpCommon.Message.Server;
using Newtonsoft.Json;
using Server.Agency;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using Server.Utilities;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace Server.System
{
    /// <summary>
    /// The markers that the players share, see docs/design/markers.md
    /// </summary>
    public static class MarkerSystem
    {
        private static readonly TimeSpan PublishInterval = TimeSpan.FromSeconds(1);

        /// <summary>
        /// Taken before <see cref="Lock"/>, so that nobody waits for the disk to set a marker
        /// </summary>
        private static readonly object SaveLock = new object();
        private static readonly object Lock = new object();
        private static readonly ChangeLimit Limit = new ChangeLimit(10, TimeSpan.FromSeconds(1));
        private static readonly ChangeLimit Requests = new ChangeLimit(5, TimeSpan.FromSeconds(1));
        private static readonly HashSet<string> ToldToWait = new HashSet<string>();
        private static MarkerList _list = new MarkerList();
        private static bool _publishing;
        private static bool _unsaved;
        private static DateTime _publishedAt;

        private static string FilePath => Path.Combine(ServerContext.UniverseDirectory, "Markers.json");

        public static void Load()
        {
            lock (Lock)
            {
                _list = new MarkerList();
                if (!File.Exists(FilePath)) return;
                try
                {
                    _list.Markers.AddRange(JsonConvert.DeserializeObject<SharedMarker[]>(File.ReadAllText(FilePath)));
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Could not read {FilePath}, so there are no markers. The file is kept as .broken: {e.Message}");
                    File.Move(FilePath, FilePath + ".broken", true);
                }
            }
        }

        /// <summary>
        /// The game of this player runs and wants the list. It asks once.
        /// </summary>
        public static void Requested(ClientStructure client)
        {
            lock (Lock)
            {
                if (Requests.Allows(client.PlayerName, DateTime.UtcNow)) SendTo(client);
            }
        }

        public static void Set(ClientStructure client, SharedMarker marker)
        {
            lock (Lock)
            {
                if (!MayChange(client)) return;

                _list.RemoveOfGoneAgencies(AgencyStore.Agencies.ContainsKey);
                var refusal = _list.Set(marker, client.PlayerName, client.AgencyId, out var changed);
                if (refusal != MarkerRefusal.None) Refuse(client, refusal);
                if (changed) PublishSoon();
            }
        }

        public static void Remove(ClientStructure client, Guid id)
        {
            lock (Lock)
            {
                if (MayChange(client) && _list.Remove(id, client.AgencyId)) PublishSoon();
            }
        }

        private static bool MayChange(ClientStructure client)
        {
            if (Limit.Allows(client.PlayerName, DateTime.UtcNow))
            {
                ToldToWait.Remove(client.PlayerName);
                return true;
            }

            if (ToldToWait.Add(client.PlayerName)) Refuse(client, MarkerRefusal.TooFast);
            return false;
        }

        /// <summary>
        /// The first change goes out at once. Those of the next second go out together, not on the thread that receives everything.
        /// </summary>
        private static void PublishSoon()
        {
            _unsaved = true;
            if (_publishing) return;

            _publishing = true;
            var wait = _publishedAt + PublishInterval - DateTime.UtcNow;
            Task.Delay(wait > TimeSpan.Zero ? wait : TimeSpan.Zero).ContinueWith(_ => Publish(), TaskScheduler.Default);
        }

        private static void Publish()
        {
            lock (Lock)
            {
                _publishing = false;
                _publishedAt = DateTime.UtcNow;
                foreach (var client in ClientRetriever.GetAuthenticatedClients()) SendTo(client);
            }

            try
            {
                Save();
            }
            catch (Exception e)
            {
                LunaLog.Error($"Could not save the markers, the next backup tries again: {e.Message}");
            }
        }

        public static void Save()
        {
            lock (SaveLock)
            {
                string text;
                lock (Lock)
                {
                    if (!_unsaved) return;
                    text = JsonConvert.SerializeObject(_list.Markers, Formatting.Indented);
                    _unsaved = false;
                }

                try
                {
                    AgencyVesselMap.AtomicWrite(FilePath, text);
                }
                catch
                {
                    lock (Lock) _unsaved = true;
                    throw;
                }
            }
        }

        private static void Refuse(ClientStructure client, MarkerRefusal reason)
        {
            var message = ServerContext.ServerMessageFactory.CreateNewMessageData<MarkerRefusedMsgData>();
            message.Reason = reason;
            MessageQueuer.SendToClient<MarkerSrvMsg>(client, message);
        }

        public static void Remove(ClientStructure client, Guid id)
        {
            lock (Lock)
            {
                if (!_list.Remove(id, client.AgencyId)) return;
                Save();
            }
            SendToAll();
        }

        private static void SendTo(ClientStructure client)
        {
            var message = ServerContext.ServerMessageFactory.CreateNewMessageData<MarkerListMsgData>();
            // Sent under the lock, so that an older list never comes last.
            lock (Lock)
            {
                message.Markers = _list.SeenBy(client.AgencyId);
                MessageQueuer.SendToClient<MarkerSrvMsg>(client, message);
            }
        }
    }
}
