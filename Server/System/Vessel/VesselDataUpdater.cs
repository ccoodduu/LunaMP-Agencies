using LunaConfigNode.CfgNode;
using Server.Log;
using Server.Settings.Structures;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Server.System.Vessel
{
    /// <summary>
    /// We try to avoid working with protovessels as much as possible as they can be huge files.
    /// This class patches the vessel file with the information messages we receive about a position and other vessel properties.
    /// This way we send the whole vessel definition only when there are parts that have changed 
    /// </summary>
    public partial class VesselDataUpdater
    {
        #region Semaphore

        /// <summary>
        /// To not overwrite our own data we use a lock
        /// </summary>
        private static readonly ConcurrentDictionary<Guid, object> Semaphore = new ConcurrentDictionary<Guid, object>();

        private static readonly ChangesInOrder<Guid> Changes = new ChangesInOrder<Guid>("a vessel");

        /// <summary>
        /// Counts the received definitions
        /// </summary>
        private static long _received;
        private static readonly ConcurrentDictionary<long, Task> BeingStored = new ConcurrentDictionary<long, Task>();

        /// <summary>
        /// Vessels that were removed, and how many definitions had been received until then
        /// </summary>
        private static readonly ConcurrentDictionary<Guid, long> RemovedAfter = new ConcurrentDictionary<Guid, long>();

        #endregion

        /// <summary>Vessels have arrived that are not in the store yet.</summary>
        public static bool IsBusy => !BeingStored.IsEmpty;

        /// <summary>
        /// Sets ORBIT IDENT from the reference body name when provided (e.g. from position or update messages).
        /// </summary>
        internal static void ApplyOrbitIdent(Classes.Vessel vessel, string bodyName)
        {
            if (string.IsNullOrEmpty(bodyName)) return;

            if (vessel.Orbit.Exists("IDENT"))
                vessel.Orbit.Update("IDENT", bodyName);
            else
                vessel.Orbit.Add(new CfgNodeValue<string, string>("IDENT", bodyName));
        }

        /// <summary>
        /// Ends when all vessels are stored that were received so far
        /// </summary>
        public static Task ReceivedAreStoredAsync() => Task.WhenAll(BeingStored.Values.Select(storing => storing.ContinueWith(_ => { })));

        /// <summary>Returns when everything about this vessel is stored that came before</summary>
        internal static bool WaitForChanges(Guid vesselId) => Changes.WaitForAll(vesselId);

        /// <summary>The same for all vessels. False when it takes too long</summary>
        internal static bool WaitForChanges(TimeSpan limit) => Changes.WaitForAll(limit);

        /// <summary>Call it when a vessel is removed. What was received of it and is not stored yet would bring it back.</summary>
        internal static void ForgetReceived(Guid vesselId)
        {
            var received = Interlocked.Read(ref _received);
            RemovedAfter[vesselId] = received;
            Changes.Add(vesselId, () => RemovedAfter.TryRemove(new KeyValuePair<Guid, long>(vesselId, received)));
        }

        /// <summary>
        /// Raw updates a vessel in the dictionary and takes care of the locking in case we received another vessel message type
        /// </summary>
        public static Task RawConfigNodeInsertOrUpdate(Guid vesselId, string vesselDataInConfigNodeFormat, bool isNewVessel)
        {
            var ownershipEpoch=global::Server.Agency.AgencyVesselMap.CaptureEpoch();
            var order = Interlocked.Increment(ref _received);
            var storing = new Task(() =>
            {
                // The insert is scheduled asynchronously, so a VesselRemove for the same vessel may arrive
                // while this task is queued. Re-check the kill list before touching the store so a delayed
                // insert cannot resurrect a vessel that has since been removed (e.g. revert-to-editor).
                if (VesselContext.IsGone(vesselId)) return;

                var vessel = new Classes.Vessel(vesselDataInConfigNodeFormat);
                if (GeneralSettings.SettingsStore.ModControl)
                {
                    var vesselParts = vessel.Parts.GetAllValues().Select(p => p.Fields.GetSingle("name").Value);
                    var bannedParts = vesselParts.Except(ModFileSystem.ModControl.AllowedParts);
                    if (bannedParts.Any())
                    {
                        LunaLog.Warning($"Received a vessel with BANNED parts! {vesselId}");
                        return;
                    }
                }
                lock (global::Server.Agency.AgencyVesselMap.TransactionGate)
                lock (Semaphore.GetOrAdd(vesselId, new object()))
                {
                    if(!global::Server.Agency.AgencyVesselMap.CanApplyEpoch(vesselId,ownershipEpoch)) return;
                    // Re-check under the per-vessel lock to close the race against HandleVesselRemove,
                    // which now publishes to RemovedVessels before clearing the store entry.
                    if (VesselContext.IsGone(vesselId) || RemovedAfter.TryGetValue(vesselId, out var after) && order <= after) return;

                    // A proto queued before a removal must not re-add a vessel that existed when it arrived but is gone now (the
                    // removal also dropped its ownership record). The revision check is not applicable here: every Set bumps it.
                    if (!isNewVessel && !VesselStoreSystem.VesselExists(vesselId)) return;

                    KeepFlightPlan(vesselId, vessel);
                    VesselStoreSystem.CurrentVessels.AddOrUpdate(vesselId, vessel, (key, existingVal) => vessel);
                    CouplingSystem.VesselStored(vesselId, vessel);
                    KeepCrewOutside(vesselId, vessel);
                }
            });
            BeingStored[order] = storing;
            storing.ContinueWith(_ => BeingStored.TryRemove(order, out var _), TaskScheduler.Default);
            return Changes.Add(vesselId, storing);
        }
    }
}
