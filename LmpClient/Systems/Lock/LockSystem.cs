using LmpClient.Base;
using LmpClient.Events;
using LmpClient.Harmony;
using LmpClient.Network;
using LmpClient.Systems.KscWalk;
using LmpClient.Systems.SettingsSys;
using LmpClient.Utilities;
using LmpClient.VesselUtilities;
using LmpCommon.Locks;
using LmpCommon.Message.Data.Lock;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace LmpClient.Systems.Lock
{
    /// <summary>
    /// This system control the locks
    /// </summary>
    public class LockSystem : MessageSystem<LockSystem, LockMessageSender, LockMessageHandler>
    {
        public static LockStore LockStore { get; } = new LockStore();
        public static LockQuery LockQuery { get; } = new LockQuery(LockStore);

        #region Base overrides

        public override string SystemName { get; } = nameof(LockSystem);

        protected override void OnDisabled()
        {
            base.OnDisabled();
            LockStore.ClearAllLocks();
        }

        #endregion

        #region Public methods

        /// <summary>
        /// Call it when a decision depends on who has a lock now, right after a loading screen
        /// </summary>
        public void HandleReceivedLocks() => ReadAndHandleAllReceivedMessages();

        #region AcquireLocks

        /// <summary>
        /// Acquire the specified lock by sending a message to the server.
        /// </summary>
        /// <param name="lockDefinition">The definition of the lock to acquire</param>
        /// <param name="force">Force the acquire. Usually false unless in dockings.</param>
        /// <param name="immediate">Acquire the lock immediately without waiting confirmation from the server</param>
        private void AcquireLock(LockDefinition lockDefinition, bool force = false, bool immediate = false)
        {
            if ((lockDefinition.Type == LockType.Control || lockDefinition.Type == LockType.Update) && LmpClient.VesselUtilities.MissingBases.Holds(lockDefinition.VesselId))
                return;
            if (lockDefinition.Type == LockType.Control && LmpClient.Systems.Agency.AgencySystem.OwnershipEnabled)
            {
                if (!LmpClient.Systems.Agency.AgencySystem.Singleton.CanControlVessel(lockDefinition.VesselId) || LmpClient.Systems.Agency.VesselPublicationGuard.Pending) return;
                immediate = false;
            }
            var msgData = NetworkMain.CliMsgFactory.CreateNewMessageData<LockAcquireMsgData>();
            msgData.Lock = lockDefinition;
            msgData.Force = force;

            MessageSender.SendMessage(msgData);

            if (force && immediate)
            {
                VesselCommon.CatchUpBeforeTakingOver(lockDefinition);
                LockStore.AddOrUpdateLock(lockDefinition);
            }
        }

        /// <summary>
        /// Acquire the control lock on the given vessel
        /// </summary>
        public void AcquireControlLock(Guid vesselId, bool force = false, bool immediate = false)
        {
            if (!LockQuery.ControlLockBelongsToPlayer(vesselId, SettingsSystem.CurrentSettings.PlayerName))
                AcquireLock(new LockDefinition(LockType.Control, SettingsSystem.CurrentSettings.PlayerName, vesselId), force, immediate);
        }

        /// <summary>
        /// Acquire the kerbal lock on the given kerbal
        /// </summary>
        public void AcquireKerbalLock(string kerbalName, bool force = false, bool immediate = false)
        {
            if (!LockQuery.KerbalLockBelongsToPlayer(kerbalName, SettingsSystem.CurrentSettings.PlayerName))
                AcquireLock(new LockDefinition(LockType.Kerbal, SettingsSystem.CurrentSettings.PlayerName, kerbalName), force, immediate);
        }

        /// <summary>
        /// Acquire the kerbal lock on the given vessel
        /// </summary>
        public void AcquireKerbalLock(Vessel vessel, bool force = false, bool immediate = false)
        {
            if (vessel == null) return;
            foreach (var kerbal in vessel.GetVesselCrew())
            {
                if (kerbal == null) continue;
                if (!LockQuery.KerbalLockBelongsToPlayer(kerbal.name, SettingsSystem.CurrentSettings.PlayerName))
                    AcquireLock(new LockDefinition(LockType.Kerbal, SettingsSystem.CurrentSettings.PlayerName, kerbal.name), force, immediate);
            }
        }

        /// <summary>
        /// Acquire the kerbal lock on the given vessel
        /// </summary>
        public void AcquireKerbalLock(Guid vesselId, bool force = false, bool immediate = false)
        {
            AcquireKerbalLock(FlightGlobals.FindVessel(vesselId), force, immediate);
        }

        /// <summary>
        /// Become the given kerbal, if no other player is
        /// </summary>
        public void AcquireAvatarLock(string kerbalName)
        {
            AcquireLock(new LockDefinition(LockType.Avatar, SettingsSystem.CurrentSettings.PlayerName, kerbalName));
        }

        /// <summary>
        /// Acquire the update lock on the given vessel
        /// </summary>
        public void AcquireUpdateLock(Guid vesselId, bool force = false, bool immediate = false)
        {
            if (!LockQuery.UpdateLockBelongsToPlayer(vesselId, SettingsSystem.CurrentSettings.PlayerName))
                AcquireLock(new LockDefinition(LockType.Update, SettingsSystem.CurrentSettings.PlayerName, vesselId), force, immediate);
        }

        /// <summary>
        /// Acquire the unloaded update lock on the given vessel
        /// </summary>
        public void AcquireUnloadedUpdateLock(Guid vesselId, bool force = false, bool immediate = false)
        {
            if (!LockQuery.UnloadedUpdateLockBelongsToPlayer(vesselId, SettingsSystem.CurrentSettings.PlayerName))
                AcquireLock(new LockDefinition(LockType.UnloadedUpdate, SettingsSystem.CurrentSettings.PlayerName, vesselId), force, immediate);
        }

        /// <summary>
        /// Acquire the spectator lock on the given vessel
        /// </summary>
        public void AcquireSpectatorLock()
        {
            if (!LockQuery.SpectatorLockExists(SettingsSystem.CurrentSettings.PlayerName))
                AcquireLock(new LockDefinition(LockType.Spectator, SettingsSystem.CurrentSettings.PlayerName));
        }

        /// <summary>
        /// Acquire the asteroid lock for the current player
        /// </summary>
        public void AcquireAsteroidLock()
        {
            AcquireLock(new LockDefinition(LockType.AsteroidComet, SettingsSystem.CurrentSettings.PlayerName));
        }

        /// <summary>
        /// Acquire the contract lock for the current player.
        /// </summary>
        public void AcquireContractLock()
        {
            AcquireLock(new LockDefinition(LockType.Contract, SettingsSystem.CurrentSettings.PlayerName));
        }

        #endregion

        #region ReleaseLocks      

        /// <summary>
        /// Release the specified lock by sending a message to the server.
        /// </summary>
        private void ReleaseLock(LockDefinition lockDefinition)
        {
            if (LmpClient.Systems.Agency.VesselPublicationGuard.Pending) return;
            var msgData = NetworkMain.CliMsgFactory.CreateNewMessageData<LockReleaseMsgData>();
            msgData.Lock = lockDefinition;

            LockEvent.onLockRelease.Fire(lockDefinition);
            LockStore.RemoveLock(lockDefinition);

            MessageSender.SendMessage(msgData);
        }

        /// <summary>
        /// Release the update lock on the given vessel
        /// </summary>
        public void ReleaseUpdateLock(Guid vesselId)
        {
            ReleaseLock(new LockDefinition(LockType.Update, SettingsSystem.CurrentSettings.PlayerName, vesselId));
        }

        /// <summary>
        /// Release the given kerbal lock
        /// </summary>
        public void ReleaseKerbalLock(string kerbalName, float delayInSec)
        {
            if (delayInSec > 0)
            {
                CoroutineUtil.StartDelayedRoutine("ReleaseKerbalLock", () =>
                {
                    //Another player can have it by now
                    if (LockQuery.KerbalLockBelongsToPlayer(kerbalName, SettingsSystem.CurrentSettings.PlayerName)) ReleaseKerbalLock(kerbalName, 0);
                }, delayInSec);
            }
            else
            {
                ReleaseLock(new LockDefinition(LockType.Kerbal, SettingsSystem.CurrentSettings.PlayerName, kerbalName));
            }
        }

        /// <summary>
        /// Stop being any kerbal
        /// </summary>
        public void ReleaseAvatarLock()
        {
            ReleaseAllPlayerSpecifiedLocks(LockType.Avatar);
        }

        /// <summary>
        /// Give a role aboard back to the pilot
        /// </summary>
        public void ReleaseRoleLock(LockType role, Guid vesselId)
        {
            ReleaseLock(new LockDefinition(role, SettingsSystem.CurrentSettings.PlayerName, vesselId));
        }

        /// <summary>
        /// Release the spectator lock
        /// </summary>
        public void ReleaseSpectatorLock()
        {
            ReleaseLock(new LockDefinition(LockType.Spectator, SettingsSystem.CurrentSettings.PlayerName));
        }

        /// <summary>
        /// Release all the locks (unloaded update, update, control and kerbals) of a vessel
        /// </summary>
        public void ReleaseAllVesselLocks(IEnumerable<string> crewNames, Guid vesselId, float delayInSec = 0)
        {
            if (delayInSec > 0)
            {
                CoroutineUtil.StartDelayedRoutine("ReleaseAllVesselLocks", () => ReleaseAllVesselLocksImpl(crewNames, vesselId), delayInSec);
            }
            else
            {
                ReleaseAllVesselLocksImpl(crewNames, vesselId);
            }
        }

        /// <summary>
        /// Release the specified control lock excepts the one for the vessel you give as parameter.
        /// </summary>
        public void ReleaseControlLocksExcept(Guid vesselId)
        {
            //Serialize to array as it's a concurrent collection
            var locksToRemove = LockQuery.GetAllControlLocks(SettingsSystem.CurrentSettings.PlayerName)
                .Where(v => v.VesselId != vesselId).ToArray();

            foreach (var lockToRemove in locksToRemove)
            {
                ReleaseLock(lockToRemove);
            }
        }

        /// <summary>
        /// Releases all the player locks, but not those of the own kerbal who climbs into a vessel at this moment. Another game would take them,
        /// as it does not know that yet. They end when the others hear of the boarding.
        /// </summary>
        public void ReleaseAllPlayerSpecifiedLocks(params LockType[] lockTypes)
        {
            foreach (var lockToRelease in LockQuery.GetAllPlayerLocks(SettingsSystem.CurrentSettings.PlayerName))
            {
                if (lockTypes.Contains(lockToRelease.Type) && !KscBuildingSystem.Singleton.Keeps(lockToRelease) &&
                    !(lockToRelease.VesselId != Guid.Empty && KerbalEVA_proceedAndBoard.IsBoarding(lockToRelease.VesselId)))
                    ReleaseLock(lockToRelease);
            }
        }

        /// <summary>
        /// Release all the locks you have based by type
        /// </summary>
        public void ReleasePlayerLocks(LockType type)
        {
            var playerName = SettingsSystem.CurrentSettings.PlayerName;
            IEnumerable<LockDefinition> locksToRelease;
            switch (type)
            {
                case LockType.AsteroidComet:
                    locksToRelease = LockQuery.AsteroidCometLockOwner() == playerName ?
                        new[] { LockQuery.AsteroidCometLock() } : new LockDefinition[0];
                    break;
                case LockType.Control:
                    locksToRelease = LockQuery.GetAllControlLocks(SettingsSystem.CurrentSettings.PlayerName);
                    break;
                case LockType.Kerbal:
                    locksToRelease = LockQuery.GetAllKerbalLocks(SettingsSystem.CurrentSettings.PlayerName);
                    break;
                case LockType.Update:
                    locksToRelease = LockQuery.GetAllUpdateLocks(SettingsSystem.CurrentSettings.PlayerName);
                    break;
                case LockType.UnloadedUpdate:
                    locksToRelease = LockQuery.GetAllUnloadedUpdateLocks(SettingsSystem.CurrentSettings.PlayerName);
                    break;
                case LockType.Spectator:
                    locksToRelease = LockQuery.SpectatorLockExists(SettingsSystem.CurrentSettings.PlayerName) ?
                        new[] { LockQuery.GetSpectatorLock(SettingsSystem.CurrentSettings.PlayerName) } : new LockDefinition[0];
                    break;
                case LockType.Contract:
                    locksToRelease = LockQuery.ContractLockOwner() == playerName ?
                        new[] { LockQuery.ContractLock() } : new LockDefinition[0];
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(type), type, null);
            }

            //Serialize to array as it's a concurrent collection
            foreach (var lockToRelease in locksToRelease.ToArray())
            {
                ReleaseLock(lockToRelease);
            }
        }

        #endregion

        /// <summary>
        /// Fires the relevant lock events for given vesselId
        /// </summary>
        public void FireVesselLocksEvents(Guid vesselId)
        {
            if (LockQuery.ControlLockExists(vesselId))
                LockEvent.onLockAcquire.Fire(LockQuery.GetControlLock(vesselId));
            if (LockQuery.UpdateLockExists(vesselId))
                LockEvent.onLockAcquire.Fire(LockQuery.GetUpdateLock(vesselId));
            if (LockQuery.UnloadedUpdateLockExists(vesselId))
                LockEvent.onLockAcquire.Fire(LockQuery.GetUnloadedUpdateLock(vesselId));
        }

        #endregion

        #region Private methods

        private void ReleaseAllVesselLocksImpl(IEnumerable<string> crewNames, Guid vesselId)
        {
            if (LockQuery.UnloadedUpdateLockBelongsToPlayer(vesselId, SettingsSystem.CurrentSettings.PlayerName))
                ReleaseLock(new LockDefinition(LockType.UnloadedUpdate, SettingsSystem.CurrentSettings.PlayerName, vesselId));
            if (LockQuery.UpdateLockBelongsToPlayer(vesselId, SettingsSystem.CurrentSettings.PlayerName))
                ReleaseLock(new LockDefinition(LockType.Update, SettingsSystem.CurrentSettings.PlayerName, vesselId));
            if (LockQuery.ControlLockBelongsToPlayer(vesselId, SettingsSystem.CurrentSettings.PlayerName))
                ReleaseLock(new LockDefinition(LockType.Control, SettingsSystem.CurrentSettings.PlayerName, vesselId));

            if (crewNames != null)
            {
                foreach (var kerbal in crewNames)
                {
                    if (LockQuery.KerbalLockBelongsToPlayer(kerbal, SettingsSystem.CurrentSettings.PlayerName))
                        ReleaseLock(new LockDefinition(LockType.Kerbal, SettingsSystem.CurrentSettings.PlayerName, kerbal));
                }
            }
        }

        #endregion
    }
}
