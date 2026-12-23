using LmpCommon.Message.Data.Vessel;
using Server.Agency;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Message;
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading.Tasks;

namespace Server.System
{
    /// <summary>
    /// A player who docks first tells that two vessels are one, and then sends the merged vessel. Until that one is here the server keeps
    /// the smaller vessel, and gives both back when the player is gone.
    /// </summary>
    public static class CouplingSystem
    {
        private sealed class Coupling
        {
            public Guid Dominant, Weak;
            public uint WeakPart;
            public ClientStructure Client;
            public DateTime Since;
        }

        // The merged vessel may still wait in a queue when the connection has ended.
        private static readonly TimeSpan AfterDisconnect = TimeSpan.FromSeconds(3);
        private static readonly TimeSpan AtMost = TimeSpan.FromMinutes(1);

        private static readonly ConcurrentDictionary<Guid, Coupling> Open = new ConcurrentDictionary<Guid, Coupling>();

        /// <summary>
        /// This vessel is part of another one, which has not arrived yet
        /// </summary>
        public static bool IsWaiting(Guid weak) => Open.ContainsKey(weak);

        public static void Begin(ClientStructure client, VesselCoupleMsgData data)
        {
            // Both players can see the ports touch. The second message is about the same coupling.
            if (!VesselStoreSystem.VesselExists(data.CoupledVesselId) || !Open.TryAdd(data.CoupledVesselId, new Coupling
                {
                    Dominant = data.VesselId, Weak = data.CoupledVesselId, WeakPart = data.CoupledPartFlightId, Client = client, Since = DateTime.UtcNow
                })) return;

            // One of the players may have sent the merged vessel before the other one's message came.
            foreach (var vessel in VesselStoreSystem.CurrentVessels.Where(v => v.Key == data.VesselId)) VesselStored(vessel.Key, vessel.Value);
            if (Open.TryGetValue(data.CoupledVesselId, out var coupling)) Task.Run(() => WaitForMergedVessel(coupling));
        }

        /// <summary>
        /// Call it when a vessel was stored. The parts of a docked vessel can also come in another one, when it undocked at once
        /// </summary>
        public static void VesselStored(Guid vesselId, Vessel.Classes.Vessel vessel)
        {
            if (Open.IsEmpty) return;
            foreach (var coupling in Open.Values.Where(c => c.Weak != vesselId && AgencyVesselMap.PartIds(vessel).Contains(c.WeakPart)))
            {
                if (!Open.TryRemove(coupling.Weak, out _)) continue;

                LunaLog.Debug($"Removing weak coupled vessel {coupling.Weak}");
                // Not permanently, as they might undock. All clients hear of it, the sender included.
                VesselRemovalService.Remove(new[] { coupling.Weak }, "Coupled/Docked", VesselRemovalMode.Ordinary, coupling.Client,
                    new VesselRemovalOptions { Target = VesselRemoveTarget.AllClients });
            }
        }

        private static async Task WaitForMergedVessel(Coupling coupling)
        {
            while (ServerContext.ServerRunning && Open.TryGetValue(coupling.Weak, out var current) && current == coupling)
            {
                var waited = DateTime.UtcNow - coupling.Since;
                var isConnected = ServerContext.Clients.Values.Contains(coupling.Client);
                if (waited > AtMost || !isConnected && waited > AfterDisconnect)
                {
                    if (Open.TryRemove(coupling.Weak, out _)) Restore(coupling);
                    return;
                }
                await Task.Delay(500);
            }
        }

        private static void Restore(Coupling coupling)
        {
            LunaLog.Warning($"{coupling.Client.PlayerName} docked {coupling.Weak} to {coupling.Dominant} but never sent the merged vessel. Both are separate again.");
            foreach (var client in ClientRetriever.GetAuthenticatedClients())
            {
                VesselMsgReader.SendStoredVessel(client, coupling.Dominant);
                VesselMsgReader.SendStoredVessel(client, coupling.Weak);
            }
        }
    }
}
