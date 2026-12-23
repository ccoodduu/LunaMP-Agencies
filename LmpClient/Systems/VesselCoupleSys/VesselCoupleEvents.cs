using LmpClient.Base;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.Systems.VesselRemoveSys;
using LmpClient.Systems.Warp;
using LmpClient.VesselUtilities;
using System;
using LmpCommon.Enums;

namespace LmpClient.Systems.VesselCoupleSys
{
    public class VesselCoupleEvents : SubSystem<VesselCoupleSystem>
    {
        public void CoupleStart(Part partFrom, Part partTo)
        {
            if (VesselCommon.IsSpectating || System.IgnoreEvents) return;

            //If neither the vessel 1 or vessel2 locks belong to us, ignore the coupling
            if (!LockSystem.LockQuery.UpdateLockBelongsToPlayer(partFrom.vessel.id, SettingsSystem.CurrentSettings.PlayerName) &&
                !LockSystem.LockQuery.UpdateLockBelongsToPlayer(partTo.vessel.id, SettingsSystem.CurrentSettings.PlayerName)) return;

            LunaLog.Log($"Detected part couple! Part: {partFrom.partName} Vessel: {partFrom.vessel.id} - CoupledPart: {partTo.partName} CoupledVessel: {partTo.vessel.id}");
        }

        public void CoupleComplete(Part partFrom, Part partTo, Guid removedVesselId)
        {
            if (VesselCommon.IsSpectating || System.IgnoreEvents) return;
            if (LmpClient.Systems.Agency.DockingCoordinator.DeferCouple(partFrom, partTo, removedVesselId)) return;

            //If neither the vessel 1 or vessel2 locks belong to us, ignore the coupling
            if (!LockSystem.LockQuery.UpdateLockBelongsToPlayer(partFrom.vessel.id, SettingsSystem.CurrentSettings.PlayerName) &&
                !LockSystem.LockQuery.UpdateLockBelongsToPlayer(removedVesselId, SettingsSystem.CurrentSettings.PlayerName)) return;

            LunaLog.Log($"Couple complete! Removed vessel: {removedVesselId}");

            //Yes, the couple event is called by the WEAK vessel!!
            var trigger = TriggerOf(partFrom, partTo);
            System.MessageSender.SendVesselCouple(partFrom.vessel.id, partTo.flightID, removedVesselId, partFrom.flightID, trigger);

            CompleteAccepted(partFrom.vessel.id, removedVesselId, trigger);

            //KSP is still docking, so send the vessel again when the ports, claw or seat are in their final state. If nobody controlled the
            //other vessel, nobody else might send it. But somebody who has it docks the ports too, and may have changed it since then
            var survivorId = partFrom.vessel.id;
            VesselProtoSystem.Singleton.DelayedSendVesselMessage(survivorId, 0.5f, trigger != CoupleTrigger.DockingNode, "Parts coupled",
                () => trigger != CoupleTrigger.DockingNode || !LockSystem.LockQuery.VesselBelongsToAnotherPlayer(survivorId, SettingsSystem.CurrentSettings.PlayerName));
        }

        public static CoupleTrigger TriggerOf(Part partFrom, Part partTo)
        {
            //A claw can also grab a docking port
            return partTo.FindModuleImplementing<ModuleGrappleNode>() != null || partFrom.FindModuleImplementing<ModuleGrappleNode>() != null ? CoupleTrigger.GrappleNode :
                partTo.FindModuleImplementing<ModuleDockingNode>() != null ? CoupleTrigger.DockingNode :
                partTo.FindModuleImplementing<KerbalEVA>() != null ? CoupleTrigger.Kerbal : CoupleTrigger.Other;
        }

        public static void CompleteAccepted(Guid survivorId, Guid removedVesselId, CoupleTrigger trigger)
        {
            var vessel = FlightGlobals.FindVessel(survivorId);
            if (!vessel) return;

            var ownFinalVessel = LockSystem.LockQuery.UpdateLockBelongsToPlayer(vessel.id, SettingsSystem.CurrentSettings.PlayerName);
            if (ownFinalVessel)
            {
                foreach (var kerbal in vessel.GetVesselCrew())
                {
                    LockSystem.Singleton.AcquireKerbalLock(kerbal.name, true);
                }

                JumpIfVesselOwnerIsInFuture(removedVesselId);
            }
            else
            {
                //Undocking, resources and part changes look up the part in the proto vessel
                vessel.BackupVessel();
                JumpIfVesselOwnerIsInFuture(vessel.id);
            }

            VesselRemoveSystem.Singleton.MessageSender.SendVesselRemove(removedVesselId, false, $"Coupled/Docked ({trigger})");
            VesselRemoveSystem.Singleton.DelayedKillVessel(removedVesselId, false, "Killing coupled vessel during a detected coupling", 500);
            LockSystem.Singleton.ReleaseAllVesselLocks(null, removedVesselId);
        }


        /// <summary>
        /// Jumps to the subspace of the controller vessel in case they're more advanced in time
        /// </summary>
        private static void JumpIfVesselOwnerIsInFuture(Guid vesselId)
        {
            var dominantVesselOwner = LockSystem.LockQuery.GetControlLockOwner(vesselId);
            if (dominantVesselOwner != null)
            {
                var dominantVesselOwnerSubspace = WarpSystem.Singleton.GetPlayerSubspace(dominantVesselOwner);
                WarpSystem.Singleton.WarpIfSubspaceIsMoreAdvanced(dominantVesselOwnerSubspace);
            }
        }
    }
}
