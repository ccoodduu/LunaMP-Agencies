using LmpClient.Network;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselActionGroupSys;
using LmpClient.Systems.VesselCoupleSys;
using LmpClient.Systems.VesselDecoupleSys;
using LmpClient.Systems.VesselEvaSys;
using LmpClient.Systems.VesselFairingsSys;
using LmpClient.Systems.VesselFlightPlanSys;
using LmpClient.Systems.VesselFlightStateSys;
using LmpClient.Systems.VesselPartSyncCallSys;
using LmpClient.Systems.VesselPartSyncFieldSys;
using LmpClient.Systems.VesselPartSyncUiFieldSys;
using LmpClient.Systems.VesselPositionSys;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.Systems.VesselRemoveSys;
using LmpClient.Systems.VesselResourceSys;
using LmpClient.Systems.VesselUndockSys;
using LmpClient.Systems.VesselUpdateSys;
using LmpClient.Systems.Warp;
using LmpCommon.Locks;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.VesselUtilities
{
    /// <summary>
    /// Class to hold common logic regarding the Vessel systems
    /// </summary>
    public class VesselCommon
    {
        /// <summary>
        /// In game time. While the physics runs faster, more of it passes until a message arrives.
        /// </summary>
        public static float PositionAndFlightStateMessageOffsetSec(float targetPingSec) =>
            Mathf.Clamp(NetworkStatistics.PingSec + targetPingSec, 0.250f, 2.5f) * WarpSystem.Singleton.SharedWarp.PhysicsRate;

        public static bool UpdateIsForOwnVessel(Guid vesselId)
        {
            //Ignore updates to our own vessel if we aren't spectating
            return !IsSpectating && FlightGlobals.ActiveVessel && FlightGlobals.ActiveVessel.id == vesselId;
        }

        private static bool _isSpectating;
        public static bool IsSpectating
        {
            get => HighLogic.LoadedScene == GameScenes.FLIGHT && FlightGlobals.ActiveVessel != null && _isSpectating;
            set => _isSpectating = value;
        }

        /// <summary>
        /// Return the controlled vessel ids
        /// </summary>
        public static IEnumerable<Guid> GetControlledVesselIds()
        {
            return LockSystem.LockQuery.GetAllControlLocks()
                .Select(v => v.VesselId);
        }

        /// <summary>
        /// Removes the specified vessel from the vessel systems
        /// </summary>
        public static void RemoveVesselFromSystems(Guid vesselId)
        {
            VesselPositionSystem.Singleton.RemoveVessel(vesselId);
            VesselFlightStateSystem.Singleton.RemoveVessel(vesselId);
            VesselResourceSystem.Singleton.RemoveVessel(vesselId);
            VesselProtoSystem.Singleton.RemoveVessel(vesselId);
            VesselPartSyncFieldSystem.Singleton.RemoveVessel(vesselId);
            VesselPartSyncUiFieldSystem.Singleton.RemoveVessel(vesselId);
            VesselPartSyncCallSystem.Singleton.RemoveVessel(vesselId);
            VesselFairingsSystem.Singleton.RemoveVessel(vesselId);
            VesselCoupleSystem.Singleton.RemoveVessel(vesselId);
            VesselDecoupleSystem.Singleton.RemoveVessel(vesselId);
            VesselUndockSystem.Singleton.RemoveVessel(vesselId);
            VesselEvaSystem.Singleton.RemoveVessel(vesselId);
            VesselFlightPlanSystem.Singleton.RemoveVessel(vesselId);
        }

        /// <summary>
        /// The vessels for which nothing waits any more at this moment
        /// </summary>
        private static readonly HashSet<Guid> CatchingUp = new HashSet<Guid>();
        internal static bool IsCatchingUp(Guid vesselId) => CatchingUp.Contains(vesselId);

        /// <summary>
        /// Call this before another player than until now gets a vessel. Once it is ours nobody looks at what still waits for it any more, and a
        /// kerbal who stood up would still sit there. And the clock of another player says nothing about when it should happen.
        /// </summary>
        public static void CatchUpBeforeTakingOver(LockDefinition taken)
        {
            if (taken.Type != LockType.Control && taken.Type != LockType.Update && taken.Type != LockType.UnloadedUpdate || !DoVesselChecks(taken.VesselId)) return;

            var owner = LockSystem.LockQuery.GetUpdateLockOwner(taken.VesselId);
            if (taken.Type == LockType.UnloadedUpdate && owner != null) return; //The owner keeps the vessel
            if (taken.PlayerName != SettingsSystem.CurrentSettings.PlayerName && (owner == null || owner == taken.PlayerName)) return;

            CatchUpWith(taken.VesselId, true);
        }

        /// <summary>
        /// What happened to a vessel waits for the moment that we show of it. But some messages take effect at once, for example when the vessel
        /// is gone. Before that everything else has to happen, also the split that makes the vessel.
        /// </summary>
        public static void CatchUpWith(Guid vesselId, bool loadVersions = false)
        {
            if (!CatchingUp.Add(vesselId)) return;
            try
            {
                VesselDecoupleSystem.Singleton.ReadReceivedDecouples();
                VesselUndockSystem.Singleton.ReadReceivedUndocks();
                foreach (var parent in VesselProtoSystem.ParentsOfWaitingSplits(vesselId).ToArray()) CatchUpWith(parent);

                VesselUpdateSystem.Singleton.ProcessVesselUpdates();
                VesselActionGroupSystem.Singleton.ProcessVesselActionGroups();
                VesselPartSyncFieldSystem.Singleton.ProcessVesselPartSyncs();
                VesselPartSyncUiFieldSystem.Singleton.ProcessVesselPartUiFieldsSyncs();
                VesselPartSyncCallSystem.Singleton.ProcessVesselPartSyncCalls();
                VesselResourceSystem.Singleton.ProcessVesselResources();
                VesselFairingsSystem.Singleton.ProcessVesselFairings();
                VesselDecoupleSystem.Singleton.HandleReceivedDecouples();
                VesselUndockSystem.Singleton.HandleReceivedUndocks();
                if (loadVersions) VesselProtoSystem.Singleton.LoadReceivedVessels(vesselId);
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Error applying what still waited for vessel {vesselId}: {e}");
            }
            finally
            {
                CatchingUp.Remove(vesselId);
            }
        }

        /// <summary>
        /// Check if there are other player controlled vessels nearby
        /// </summary>
        /// <returns></returns>
        public static bool PlayerVesselsNearby()
        {
            if (FlightGlobals.ActiveVessel != null)
            {
                // ReSharper disable once LoopCanBeConvertedToQuery
                // ReSharper disable once ForCanBeConvertedToForeach
                for (var i = 0; i < FlightGlobals.VesselsLoaded.Count; i++)
                {
                    if (FlightGlobals.VesselsLoaded[i] != FlightGlobals.ActiveVessel)
                        return true;
                }

                return false;

                //TODO: I simplified this method as it generates a lot of garbage since it's called on every frame
                ////If there is someone spectating us then return true and update it fast;
                //if (IsSomeoneSpectatingUs)
                //{
                //    return true;
                //}

                //var controlledVesselsIds = GetControlledVesselIds();
                //var loadedVesselIds = FlightGlobals.VesselsLoaded?.Where(v => v != null).Select(v => v.id);

                //if (loadedVesselIds != null)
                //    return controlledVesselsIds.Intersect(loadedVesselIds).Any(v => v != FlightGlobals.ActiveVessel?.id);
            }

            return false;
        }

        /// <summary>
        /// Check if we should apply a message to the given vesselId
        /// </summary>
        public static bool DoVesselChecks(Guid vesselId)
        {
            //Ignore updates if vessel is in kill list
            if (VesselRemoveSystem.Singleton.VesselWillBeKilled(vesselId))
                return false;

            //Ignore updates for the vessels that we control or update
            return !LockSystem.LockQuery.PlayerUpdatesVessel(vesselId, SettingsSystem.CurrentSettings.PlayerName);
        }

        /// <summary>
        /// Return all the vessels except the active one that we have the update lock and that are loaded
        /// </summary>
        public static IEnumerable<Vessel> GetSecondaryVessels()
        {
            //We don't need to check if vessel is in safety bubble as the update locks are updated accordingly
            return LockSystem.LockQuery.GetAllUpdateLocks(SettingsSystem.CurrentSettings.PlayerName)
                .Select(l => FlightGlobals.VesselsLoaded.FirstOrDefault(v => v && v.id == l.VesselId))
                .Where(v => v && (FlightGlobals.ActiveVessel == null || v != FlightGlobals.ActiveVessel));
        }

        /// <summary>
        /// Return all the that we have the unloaded update lock ONLY.
        /// </summary>
        public static IEnumerable<Vessel> GetUnloadedSecondaryVessels()
        {
            //We don't need to check if vessel is in safety bubble as the update locks are updated accordingly
            return LockSystem.LockQuery.GetAllUnloadedUpdateLocks(SettingsSystem.CurrentSettings.PlayerName)
                .Select(l => FlightGlobals.VesselsUnloaded.FirstOrDefault(v => v && v.id == l.VesselId))
                .Where(v => v && (FlightGlobals.ActiveVessel == null || v != FlightGlobals.ActiveVessel));
        }
    }
}
