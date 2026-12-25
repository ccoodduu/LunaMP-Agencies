using Lidgren.Network;
using LmpCommon.Enums;
using LmpCommon.Message.Data.PlayerConnection;
using LmpCommon.Message.Server;
using Server.Context;
using Server.Discord;
using Server.Log;
using Server.Plugin;
using Server.Reports;
using Server.Server;
using Server.System;
using System;
using System.Linq;

namespace Server.Client
{
    public class ClientConnectionHandler
    {
        public static void ConnectClient(NetConnection newClientConnection)
        {
            var newClientObject = new ClientStructure(newClientConnection);

            LmpPluginHandler.FireOnClientConnect(newClientObject);

            ServerContext.Clients.TryAdd(newClientObject.Endpoint, newClientObject);
            LunaLog.Debug($"Online Players: {ServerContext.PlayerCount}, connected: {ServerContext.Clients.Count}");
        }

        public static void DisconnectClient(ClientStructure client, string reason = "")
        {
            if (!string.IsNullOrEmpty(reason))
                LunaLog.Debug($"{client.PlayerName} sent Connection end message, reason: {reason}");

            if (client.Authenticated && !string.IsNullOrEmpty(client.UniqueIdentifier))
                global::Server.Agency.AgencyVesselMap.CancelPendingSplits(client.UniqueIdentifier, client.ConnectionTime.Ticks);
            CouplingSystem.Leave(client);
            global::Server.Agency.AgencyEconomyStore.CancelPending(client);
            global::Server.Agency.VesselOwnershipSystem.Disconnect(client);
            //Remove Clients from list
            if (ServerContext.Clients.ContainsKey(client.Endpoint))
            {
                ServerContext.Clients.TryRemove(client.Endpoint, out client);
                LunaLog.Debug($"Online Players: {ServerContext.PlayerCount}, connected: {ServerContext.Clients.Count}");
            }

            var crew = Array.Empty<string>();
            if (client.ConnectionStatus != ConnectionStatus.Disconnected)
            {
                client.ConnectionStatus = ConnectionStatus.Disconnected;
                LmpPluginHandler.FireOnClientDisconnect(client);
                if (client.Authenticated)
                {
                    var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<PlayerConnectionLeaveMsgData>();
                    msgData.PlayerName = client.PlayerName;

                    MessageQueuer.RelayMessage<PlayerConnectionSrvMsg>(client, msgData);
                    crew = LockSystem.LockQuery.GetAllKerbalLocks(client.PlayerName).Select(held => held.KerbalName).ToArray();
                    LockSystem.ReleasePlayerLocks(client);
                    AboardSystem.Leave(client);
                    SharedEditorSystem.Leave(client, false);
                    WarpSystem.RemoveSubspace(client.Subspace);
                    SharedClockSystem.Leave(client);
                    DiscordSystem.PlayerLeft(client.PlayerName);
                    QuicksaveSystem.Leave(client);
                    ReportSystem.Leave(client);
                }

                try
                {
                    client.Connection?.Disconnect(reason);
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Error closing client Connection: {e.Message}");
                }
            }

            if (crew.Length > 0) _ = KerbalSystem.BringLostCrewHomeAsync(client.PlayerName, crew);

            //As this is the last client that is connected to the server, run a safety backup once they disconnect
            if (ServerContext.Clients.Count == 0)
            {
                BackupSystem.RunBackup();
            }
        }
    }
}
