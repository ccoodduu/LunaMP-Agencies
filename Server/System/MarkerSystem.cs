using LmpCommon.Markers;
using LmpCommon.Message.Data.Marker;
using LmpCommon.Message.Server;
using Newtonsoft.Json;
using Server.Agency;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using System;
using System.IO;

namespace Server.System
{
    /// <summary>
    /// The markers that the players share, see docs/design/markers.md
    /// </summary>
    public static class MarkerSystem
    {
        private static readonly object Lock = new object();
        private static MarkerList _list = new MarkerList();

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

        public static void Set(ClientStructure client, SharedMarker marker)
        {
            lock (Lock)
            {
                _list.RemoveOfGoneAgencies(AgencyStore.Agencies.ContainsKey);
                var refusal = _list.Set(marker, client.PlayerName, client.AgencyId);
                if (refusal != MarkerRefusal.None)
                {
                    Refuse(client, refusal);
                    return;
                }
                Save();
            }
            SendToAll();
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

        public static void SendTo(ClientStructure client)
        {
            var message = ServerContext.ServerMessageFactory.CreateNewMessageData<MarkerListMsgData>();
            // Sent under the lock, so that an older list never comes last.
            lock (Lock)
            {
                message.Markers = _list.SeenBy(client.AgencyId);
                MessageQueuer.SendToClient<MarkerSrvMsg>(client, message);
            }
        }

        private static void SendToAll()
        {
            foreach (var client in ClientRetriever.GetAuthenticatedClients()) SendTo(client);
        }

        private static void Save() => AgencyVesselMap.AtomicWrite(FilePath, JsonConvert.SerializeObject(_list.Markers, Formatting.Indented));
    }
}
