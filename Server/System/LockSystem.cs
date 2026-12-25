using Server.Diagnostics;
using LmpCommon.Aboard;
using LmpCommon.Locks;
using Server.Client;
using Server.Settings.Structures;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace Server.System
{
    public class LockSystem
    {
        private static readonly LockStore LockStore = new LockStore();
        public static readonly LockQuery LockQuery = new LockQuery(LockStore);

        /// <summary>
        /// The player of each agency who generates its contracts, when every agency has a pool of its own. LockStore has room for
        /// one contract lock only.
        /// </summary>
        private static readonly ConcurrentDictionary<Guid, string> ContractHolders = new ConcurrentDictionary<Guid, string>();

        public static bool IsAgencyContractLock(LockType type) => type == LockType.Contract && GeneralSettings.SettingsStore.AgencyContractsPoolPerAgency;

        public static LockDefinition GetAgencyContractLock(Guid agencyId)
            => ContractHolders.TryGetValue(agencyId, out var holder) ? new LockDefinition(LockType.Contract, holder) : null;

        /// <summary>A player may have changed agency since taking the lock.</summary>
        public static Guid AgencyOfContractHolder(string playerName) => ContractHolders.FirstOrDefault(entry => entry.Value == playerName).Key;

        private static bool AcquireAgencyContractLock(string playerName, bool force, out bool repeatedAcquire)
        {
            var agencyId = ClientRetriever.GetClientByName(playerName)?.AgencyId ?? Guid.Empty;
            var taken = ContractHolders.TryGetValue(agencyId, out var holder);
            repeatedAcquire = taken && holder == playerName;
            if (taken && !repeatedAcquire && !force) return false;

            ContractHolders[agencyId] = playerName;
            return true;
        }

        public static bool AcquireLock(LockDefinition lockDef, bool force, out bool repeatedAcquire)
        {
            var gate = global::Server.Agency.AgencyVesselMap.TransactionGate;
            var callerHoldsGate = global::System.Threading.Monitor.IsEntered(gate);
            bool accepted, wasHeld;
            lock(gate)
            {
                wasHeld = LockQuery.LockExists(lockDef);
                accepted = AcquireLocked(lockDef,force,out repeatedAcquire);
            }
            // A coordinating caller emits its own result after leaving the outer gate.
            if (!callerHoldsGate)
            {
                var result = accepted ? (repeatedAcquire ? "repeated" : "accepted") : "denied";
                var reason = accepted ? "" : wasHeld ? "held" : "permission";
                PlaytestDiagnostics.Write("lock.acquire", () => $"type={lockDef.Type} vessel={lockDef.VesselId} result={result} reason={reason} force={force}");
            }
            return accepted;
        }

        private static bool AcquireLocked(LockDefinition lockDef,bool force,out bool repeatedAcquire)
        {
            repeatedAcquire = false;
            if (IsAgencyContractLock(lockDef.Type)) return AcquireAgencyContractLock(lockDef.PlayerName, force, out repeatedAcquire);
            if (VesselContext.IsGone(lockDef.VesselId)) return false;
            if (lockDef.Type == LockType.Control && global::Server.Agency.VesselOwnershipSystem.Enabled && !global::Server.Agency.VesselOwnershipSystem.CanControl(ClientRetriever.GetClientByName(lockDef.PlayerName), lockDef.VesselId)) return false;

            //Player tried to acquire a lock that they already own
            if (LockQuery.LockBelongsToPlayer(lockDef.Type, lockDef.VesselId, lockDef.KerbalName, lockDef.PlayerName))
            {
                repeatedAcquire = true;
                return true;
            }

            // Who flies a vessel also tells where it is. A game that has just loaded it may not know yet that somebody flies it.
            if ((lockDef.Type == LockType.Update || lockDef.Type == LockType.UnloadedUpdate) && LockQuery.ControlLockExists(lockDef.VesselId) &&
                !LockQuery.ControlLockBelongsToPlayer(lockDef.VesselId, lockDef.PlayerName)) return false;

            if (force || !LockQuery.LockExists(lockDef))
            {
                if (lockDef.Type == LockType.Control)
                {
                    //If they acquired a control lock they probably switched vessels or something like that and they can only have one control lock.
                    //So remove the other control locks just for safety... Who flies does everything that nobody else has, so also needs no role
                    var controlLocks = LockQuery.GetAllPlayerLocks(lockDef.PlayerName).Where(l => l.Type == LockType.Control || AboardRoles.IsRole(l.Type));
                    foreach (var control in controlLocks)
                        ReleaseLock(control);
                }

                LockStore.AddOrUpdateLock(lockDef);
                return true;
            }
            return false;
        }

        public static bool ReleaseLock(LockDefinition lockDef)
        {
            lock(global::Server.Agency.AgencyVesselMap.TransactionGate) return ReleaseLocked(lockDef);
        }

        private static bool ReleaseLocked(LockDefinition lockDef)
        {
            if (IsAgencyContractLock(lockDef.Type))
                return ContractHolders.TryRemove(new KeyValuePair<Guid, string>(AgencyOfContractHolder(lockDef.PlayerName), lockDef.PlayerName));

            if (LockQuery.LockBelongsToPlayer(lockDef.Type, lockDef.VesselId, lockDef.KerbalName, lockDef.PlayerName))
            {
                LockStore.RemoveLock(lockDef);
                if (lockDef.Type == LockType.Avatar) AvatarMemorySystem.Remember(lockDef.KerbalName, lockDef.PlayerName);
                return true;
            }

            return false;
        }

        public static void ReleasePlayerLocks(ClientStructure client)
        {
            var removeList = LockQuery.GetAllPlayerLocks(client.PlayerName).ToList();
            if (AgencyOfContractHolder(client.PlayerName) != Guid.Empty) removeList.Add(new LockDefinition(LockType.Contract, client.PlayerName));

            foreach (var lockToRemove in removeList)
            {
                LockSystemSender.ReleaseAndSendLockReleaseMessage(client, lockToRemove);
            }
        }
    }
}
