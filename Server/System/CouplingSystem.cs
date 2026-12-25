using LmpCommon.Message.Data.Vessel;
using Server.Agency;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Message;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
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
            public HashSet<uint> WeakParts;

            /// <summary>
            /// The newest version of the dominant vessel with these parts, null until the first one came
            /// </summary>
            public string Merged;

            /// <summary>
            /// The player sent the merged vessel, but it lacked another one that had docked just before
            /// </summary>
            public bool Refused;

            /// <summary>
            /// Something left the dominant vessel since then, so it can lack these parts
            /// </summary>
            public bool HasSplit;
        }

        // The merged vessel may still wait in a queue when the connection has ended.
        private static readonly TimeSpan AfterDisconnect = TimeSpan.FromSeconds(3);
        private static readonly TimeSpan AtMost = TimeSpan.FromMinutes(1);

        // A game hears of a coupling after a second or so, and until then sends the vessel without the other one.
        private static readonly TimeSpan LateCopies = TimeSpan.FromSeconds(10);

        private static readonly ConcurrentDictionary<Guid, Coupling> Open = new ConcurrentDictionary<Guid, Coupling>();
        private static readonly ConcurrentDictionary<Guid, Coupling> Recent = new ConcurrentDictionary<Guid, Coupling>();

        /// <summary>
        /// New vessels that a player split off and has not sent yet
        /// </summary>
        private static readonly ConcurrentDictionary<Guid, ClientStructure> SplitOff = new ConcurrentDictionary<Guid, ClientStructure>();

        private static readonly ConcurrentDictionary<Guid, byte> OlderThanSplit = new ConcurrentDictionary<Guid, byte>();

        /// <summary>
        /// This vessel is part of another one, which has not arrived yet
        /// </summary>
        public static bool IsWaiting(Guid weak) => Open.ContainsKey(weak);

        /// <summary>
        /// This vessel became part of another one a moment ago. A game that has not heard of it can still send it, for example when a kerbal
        /// climbed in. That game sends the merged vessel as soon as it knows.
        /// </summary>
        public static bool HasJustDocked(Guid weak) => Recent.ContainsKey(weak);

        public static void Begin(ClientStructure client, VesselCoupleMsgData data)
        {
            if (VesselContext.IsGone(data.CoupledVesselId)) return;
            // A vessel that split off and docks again at once is not stored yet, and its definition can even come after this message.
            var begun = new Coupling
            {
                Dominant = data.VesselId, Weak = data.CoupledVesselId, WeakPart = data.CoupledPartFlightId, Client = client, Since = DateTime.UtcNow,
                WeakParts = VesselStoreSystem.CurrentVessels.TryGetValue(data.CoupledVesselId, out var weak)
                    ? new HashSet<uint>(AgencyVesselMap.PartIds(weak)) : new HashSet<uint> { data.CoupledPartFlightId }
            };
            // Both players can see the ports touch. The second message is about the same coupling, or a new try after a refusal.
            if (!Open.TryAdd(begun.Weak, begun))
            {
                if (Open.TryGetValue(begun.Weak, out var open) && open.Refused && open.Client == client) { open.Since = begun.Since; open.Refused = false; }
                return;
            }
            Recent[begun.Weak] = begun;

            // One of the players may have sent the merged vessel before the other one's message came.
            if (!OlderThanSplit.ContainsKey(data.VesselId))
                foreach (var vessel in VesselStoreSystem.CurrentVessels.Where(v => v.Key == data.VesselId)) VesselStored(vessel.Key, vessel.Value);
            if (Open.TryGetValue(data.CoupledVesselId, out var coupling)) Task.Run(() => WaitForMergedVessel(coupling));
        }

        /// <summary>
        /// The server has joined these vessels by itself
        /// </summary>
        public static void Joined(VesselCoupleMsgData data, IEnumerable<uint> weakParts, string merged)
        {
            var coupling = new Coupling { Dominant = data.VesselId, Weak = data.CoupledVesselId, WeakParts = new HashSet<uint>(weakParts) };
            Recent[coupling.Weak] = coupling;
            MergedVesselCame(coupling, merged);
        }

        private static void MergedVesselCame(Coupling coupling, string merged)
        {
            var isFirst = coupling.Merged == null;
            coupling.Merged = merged;
            if (isFirst) Task.Delay(LateCopies).ContinueWith(_ => Recent.TryRemove(new KeyValuePair<Guid, Coupling>(coupling.Weak, coupling)));
        }

        /// <summary>
        /// Something left this vessel, so it can be the docked one. The player who tells it sends the new vessel as well.
        /// </summary>
        public static void VesselSplit(ClientStructure client, Guid vesselId, Guid newVesselId)
        {
            OlderThanSplit[vesselId] = 0;
            if (!VesselStoreSystem.VesselExists(newVesselId)) SplitOff[newVesselId] = client;
            foreach (var coupling in Recent.Values.Where(c => c.Dominant == vesselId)) coupling.HasSplit = true;
            Open.TryRemove(newVesselId, out _);
            Recent.TryRemove(newVesselId, out _);
        }

        /// <summary>
        /// This player split the vessel off, so the first version comes from here, also when somebody aboard has the controls already
        /// </summary>
        public static bool HasSplitOff(ClientStructure client, Guid newVesselId) => SplitOff.TryGetValue(newVesselId, out var by) && by == client;

        public static void Leave(ClientStructure client)
        {
            foreach (var split in SplitOff.Where(s => s.Value == client)) SplitOff.TryRemove(split);
        }

        /// <summary>
        /// Call it when a vessel arrives. When it lacks one that docked a moment ago, that one would be gone with its crew. So the player gets
        /// the right vessel instead, and the own one back if it docked at the same time
        /// </summary>
        public static bool RefuseWithoutDocked(ClientStructure client, Guid vesselId, string vesselText)
        {
            var couplings = Recent.Values.Where(c => c.Dominant == vesselId && !c.HasSplit).ToArray();
            if (couplings.Length == 0) return false;

            uint[] parts;
            try { parts = AgencyVesselMap.PartIds(new Vessel.Classes.Vessel(vesselText)); }
            catch (Exception) { return false; } // Reported where the vessel is stored

            var lost = couplings.FirstOrDefault(c => c.Merged != null && !c.WeakParts.Overlaps(parts));
            if (lost == null)
            {
                foreach (var coupling in couplings.Where(c => c.WeakParts.Overlaps(parts))) MergedVesselCame(coupling, vesselText);
                return false;
            }

            LunaLog.Warning($"Refused vessel {vesselId} from {client.PlayerName}: {lost.Weak} docked to it, and is not there.");
            VesselMsgReader.SendVessel(client, vesselId, lost.Merged);
            foreach (var coupling in Open.Values.Where(c => c.Dominant == vesselId && c.Client == client))
            {
                VesselMsgReader.SendStoredVessel(client, coupling.Weak);
                coupling.Since = DateTime.UtcNow;
                coupling.Refused = true;
            }
            return true;
        }

        /// <summary>
        /// Call it when a vessel was stored. The parts of a docked vessel can also come in another one, when it undocked at once
        /// </summary>
        public static void VesselStored(Guid vesselId, Vessel.Classes.Vessel vessel)
        {
            SplitOff.TryRemove(vesselId, out _);
            OlderThanSplit.TryRemove(vesselId, out _);
            if (Open.IsEmpty) return;
            foreach (var coupling in Open.Values.Where(c => c.Weak != vesselId && AgencyVesselMap.PartIds(vessel).Contains(c.WeakPart)))
            {
                if (!Open.TryRemove(coupling.Weak, out _)) continue;
                if (vesselId != coupling.Dominant) coupling.HasSplit = true;
                if (coupling.Merged == null) MergedVesselCame(coupling, vessel.ToString());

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
                // After a refusal the pilot's game, which docked both, may still send the merged vessel.
                var isExpected = !coupling.Refused && ServerContext.Clients.Values.Contains(coupling.Client);
                if (waited > AtMost || !isExpected && waited > AfterDisconnect)
                {
                    if (Open.TryRemove(coupling.Weak, out _)) Restore(coupling);
                    return;
                }
                await Task.Delay(500);
            }
        }

        private static void Restore(Coupling coupling)
        {
            Recent.TryRemove(coupling.Weak, out _);
            if (!VesselStoreSystem.VesselExists(coupling.Weak)) return;
            LunaLog.Warning($"{coupling.Client.PlayerName} docked {coupling.Weak} to {coupling.Dominant} but never sent the merged vessel. Both are separate again.");
            foreach (var client in ClientRetriever.GetAuthenticatedClients())
            {
                VesselMsgReader.SendStoredVessel(client, coupling.Dominant);
                VesselMsgReader.SendStoredVessel(client, coupling.Weak);
            }
        }
    }
}
