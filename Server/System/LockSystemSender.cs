using LmpCommon.Aboard;
using LmpCommon.Locks;
using LmpCommon.Message.Data.Lock;
using LmpCommon.Message.Server;
using Server.Agency;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using Server.Settings.Structures;
using System.Linq;

namespace Server.System
{
    public class LockSystemSender
    {
        public static void SendAllLocks(ClientStructure client)
        {
            var allLocks = LockSystem.LockQuery.GetAllLocks();

            var contractLock = client == null ? null : LockSystem.GetAgencyContractLock(client.AgencyId);
            if (contractLock != null) allLocks = allLocks.Append(contractLock);

            var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<LockListReplyMsgData>();
            msgData.Locks = allLocks.ToArray();
            msgData.LocksCount = msgData.Locks.Length;

            MessageQueuer.SendToClient<LockSrvMsg>(client, msgData);
        }

        public static void ReleaseAndSendLockReleaseMessage(ClientStructure client, LockDefinition lockDefinition)
        {
            var contractAgency = LockSystem.AgencyOfContractHolder(lockDefinition.PlayerName);
            var lockReleaseResult = LockSystem.ReleaseLock(lockDefinition);
            if (lockReleaseResult)
            {
                var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<LockReleaseMsgData>();
                msgData.Lock = lockDefinition;
                msgData.LockResult = true;

                // Mirror the acquire scoping: per-agency Contract locks only
                // notify the agency members about a release.
                if (LockSystem.IsAgencyContractLock(lockDefinition.Type))
                {
                    MessageQueuer.RelayMessageToAgency<LockSrvMsg>(client, contractAgency, msgData);
                }
                else
                {
                    MessageQueuer.RelayMessage<LockSrvMsg>(client, msgData);
                }
                LunaLog.Debug($"{lockDefinition.PlayerName} released lock {lockDefinition}");
            }
            else
            {
                SendStoredLockData(client, lockDefinition);
                LunaLog.Debug($"{lockDefinition.PlayerName} failed to release lock {lockDefinition}");
            }
        }

        public static void SendLockAcquireMessage(ClientStructure client, LockDefinition lockDefinition, bool force)
        {
            bool acquired;
            var repeatedAcquire = false;
            LockDefinition[] otherControlLocks;
            lock (AgencyVesselMap.TransactionGate)
            {
                otherControlLocks = lockDefinition.Type != LockType.Control ? new LockDefinition[0] : LockSystem.LockQuery.GetAllPlayerLocks(lockDefinition.PlayerName)
                    .Where(l => l.Type == LockType.Control && l.VesselId != lockDefinition.VesselId || AboardRoles.IsRole(l.Type)).ToArray();
                acquired = (lockDefinition.Type != LockType.Control || VesselOwnershipSystem.CanControl(client, lockDefinition.VesselId))
                           && LockSystem.AcquireLock(lockDefinition, force, out repeatedAcquire);
            }
            var clientSummary = global::Server.Diagnostics.PlaytestDiagnostics.Client(client);
            global::Server.Diagnostics.PlaytestDiagnostics.Write("lock.acquire", () => $"{clientSummary} vessel={lockDefinition.VesselId} type={lockDefinition.Type} acquired={acquired} repeated={repeatedAcquire} force={force}");
            if (acquired)
            {
                if (lockDefinition.Type == LockType.Control && VesselStoreSystem.VesselExists(lockDefinition.VesselId)) LaunchesUnderWay.FliesOldVessel(lockDefinition.PlayerName);

                //A player controls one vessel, so this lock replaced the others. Their release may never come, so tell the other players
                foreach (var replaced in repeatedAcquire ? new LockDefinition[0] : otherControlLocks)
                {
                    var releaseData = ServerContext.ServerMessageFactory.CreateNewMessageData<LockReleaseMsgData>();
                    releaseData.Lock = replaced;
                    releaseData.LockResult = true;
                    // The player gave up the other vessel, but does not know that a role ended.
                    if (AboardRoles.IsRole(replaced.Type)) MessageQueuer.SendToAllClients<LockSrvMsg>(releaseData);
                    else MessageQueuer.RelayMessage<LockSrvMsg>(client, releaseData);
                }

                var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<LockAcquireMsgData>();
                msgData.Lock = lockDefinition;
                msgData.Force = force;

                // Per-agency contract lock: only members of the acquiring
                // player's agency hear about it. Other agencies stay
                // blissfully unaware so their first member to ask can grab
                // the lock for their own pool.
                if (LockSystem.IsAgencyContractLock(lockDefinition.Type)
                    && client != null && client.AgencyId != global::System.Guid.Empty)
                {
                    MessageQueuer.SendMessageToAgency<LockSrvMsg>(client.AgencyId, msgData);
                }
                else
                {
                    MessageQueuer.SendToAllClients<LockSrvMsg>(msgData);
                }

                //Just log it if we actually changed the value. Users might send repeated acquire locks as they take a bit of time to reach them...
                if (!repeatedAcquire)
                    LunaLog.Debug($"{lockDefinition.PlayerName} acquired lock {lockDefinition}");
            }
            else
            {
                if(VesselOwnershipSystem.Enabled && lockDefinition.Type == LockType.Control) { var denied = ServerContext.ServerMessageFactory.CreateNewMessageData<LockAcquireDeniedMsgData>(); denied.Lock=lockDefinition; denied.Reason="Craft control is unavailable or belongs to another agency."; MessageQueuer.SendToClient<LockSrvMsg>(client,denied); }
                else SendStoredLockData(client, lockDefinition);
                LunaLog.Debug($"{lockDefinition.PlayerName} failed to acquire lock {lockDefinition}");
            }
        }

        /// <summary>
        /// Whenever a release/acquire lock fails, call this method to relay the correct lock definition to the player
        /// </summary>
        private static void SendStoredLockData(ClientStructure client, LockDefinition lockDefinition)
        {
            var storedLockDef = LockSystem.IsAgencyContractLock(lockDefinition.Type)
                ? LockSystem.GetAgencyContractLock(client.AgencyId)
                : LockSystem.LockQuery.GetLock(lockDefinition.Type, lockDefinition.PlayerName, lockDefinition.VesselId, lockDefinition.KerbalName);
            if (storedLockDef != null)
            {
                var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<LockAcquireMsgData>();
                msgData.Lock = storedLockDef;
                MessageQueuer.SendToClient<LockSrvMsg>(client, msgData);
            }
        }
    }
}
