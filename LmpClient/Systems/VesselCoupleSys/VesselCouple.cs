using LmpClient.Extensions;
using LmpClient.Systems.Aboard;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.Systems.VesselRemoveSys;
using LmpClient.VesselUtilities;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Vessel;
using System;

namespace LmpClient.Systems.VesselCoupleSys
{
    /// <summary>
    /// Class that maps a message class to a system class. This way we avoid the message caching issues
    /// </summary>
    public class VesselCouple
    {
        #region Fields and Properties

        public double GameTime;
        public Guid VesselId;
        public Guid CoupledVesselId;
        public uint PartFlightId;
        public uint CoupledPartFlightId;
        public CoupleTrigger Trigger;

        private static bool _activeVesselIsWeakVessel;
        private static bool _activeVesselIsDominantVessel;

        private static Vessel _dominantVessel;
        private static Vessel _weakVessel;

        #endregion

        public bool ProcessCouple()
        {
            _activeVesselIsWeakVessel = FlightGlobals.ActiveVessel && FlightGlobals.ActiveVessel.id == CoupledVesselId;
            _activeVesselIsDominantVessel = FlightGlobals.ActiveVessel && FlightGlobals.ActiveVessel.id == VesselId;

            var coupleResult = ProcessCoupleInternal(VesselId, CoupledVesselId, PartFlightId, CoupledPartFlightId, Trigger);
            AfterCouplingEvent();

            if (!coupleResult) RemoveWeakVessel(VesselId, CoupledVesselId);

            return coupleResult;
        }

        public static bool ProcessCouple(VesselCoupleMsgData msgData)
        {
            _activeVesselIsWeakVessel = FlightGlobals.ActiveVessel && FlightGlobals.ActiveVessel.id == msgData.CoupledVesselId;
            _activeVesselIsDominantVessel = FlightGlobals.ActiveVessel && FlightGlobals.ActiveVessel.id == msgData.VesselId;

            var coupleResult = ProcessCoupleInternal(msgData.VesselId, msgData.CoupledVesselId, msgData.PartFlightId, msgData.CoupledPartFlightId, (CoupleTrigger)msgData.Trigger);
            AfterCouplingEvent();

            if (!coupleResult) RemoveWeakVessel(msgData.VesselId, msgData.CoupledVesselId);

            return coupleResult;
        }

        private static void RemoveWeakVessel(Guid vesselId, Guid coupledVesselId)
        {
            if (_activeVesselIsWeakVessel) AboardSystem.Singleton.KerbalArrivesIn(vesselId);
            VesselRemoveSystem.Singleton.KillVessel(coupledVesselId, false, "Killing coupled vessel during a undetected coupling");
        }

        private static bool ProcessCoupleInternal(Guid vesselId, Guid coupledVesselId, uint partFlightId, uint coupledPartFlightId, CoupleTrigger trigger)
        {
            _dominantVessel = null;
            _weakVessel = null;

            //We also couple when the dominant vessel is our own: the player who docked against it already did
            if (VesselRemoveSystem.Singleton.VesselWillBeKilled(vesselId))
                return false;

            //If the coupling is against our OWN vessel we must FORCE the loading
            var forceLoad = FlightGlobals.ActiveVessel && (FlightGlobals.ActiveVessel.id == vesselId || FlightGlobals.ActiveVessel.id == coupledVesselId);

            _dominantVessel = FlightGlobals.FindVessel(vesselId);
            if (_dominantVessel == null) return false;
            if (!_dominantVessel.loaded && forceLoad) _dominantVessel.Load();

            //Both players see the ports or the claw touch. Then we docked already, before we heard of the other one
            if (CrewSeats.FindPart(_dominantVessel, partFlightId) && CrewSeats.FindPart(_dominantVessel, coupledPartFlightId))
            {
                _dominantVessel = null;
                return true;
            }

            //A claw needs the point it hit and a kerbal its place in the seat. Without those, KSP tears our own vessel apart. So remove the
            //weak vessel, and wait for the merged one that the player who coupled sends
            if (trigger != CoupleTrigger.DockingNode) return false;

            _weakVessel = FlightGlobals.FindVessel(coupledVesselId);
            if (_weakVessel == null) return false;
            if (!_weakVessel.loaded && forceLoad) _weakVessel.Load();

            var protoPart = _dominantVessel.protoVessel.GetProtoPart(partFlightId);
            var coupledProtoPart = _weakVessel.protoVessel.GetProtoPart(coupledPartFlightId);
            if (protoPart != null && coupledProtoPart != null)
            {
                //A vessel that was loaded just now has no working ports yet. The player who docked sends the merged vessel
                if (protoPart.partRef && coupledProtoPart.partRef && protoPart.partRef.started && coupledProtoPart.partRef.started)
                {
                    var previousIgnore = VesselCoupleSystem.Singleton.IgnoreEvents;
                    using (LmpClient.Systems.Agency.DockingCoordinator.Replay())
                    {
                    try
                    {
                    VesselCoupleSystem.Singleton.IgnoreEvents = true;

                    //Remember! The weak vessel must couple with the DOMINANT vessel and not the other way around!

                    var weakDockingNode = coupledProtoPart.partRef.FindModuleImplementing<ModuleDockingNode>();
                    var dominantDockingNode = protoPart.partRef.FindModuleImplementing<ModuleDockingNode>();
                    if (weakDockingNode && dominantDockingNode)
                    {
                        weakDockingNode.DockToVessel(dominantDockingNode);
                        if (weakDockingNode.vessel == dominantDockingNode.vessel)
                            DockingPortUtil.SetDocked(weakDockingNode, dominantDockingNode);
                    }

                    var coupled = coupledProtoPart.partRef.vessel == protoPart.partRef.vessel;
                    if (coupled)
                    {
                        //Undocking, resources and part changes look up the part in the proto vessel
                        _dominantVessel.BackupVessel();

                        if (LockSystem.LockQuery.UpdateLockBelongsToPlayer(vesselId, SettingsSystem.CurrentSettings.PlayerName))
                        {
                            LockSystem.Singleton.AcquireKerbalLock(_dominantVessel, true);
                            VesselProtoSystem.Singleton.MessageSender.SendVesselMessage(_dominantVessel, reason: "Parts coupled");
                        }
                        else if (AboardSystem.Singleton.HasJustBoarded(vesselId, coupledVesselId))
                        {
                            //Who docked them did not know that our kerbal was aboard, and the server refused what we sent
                            VesselProtoSystem.Singleton.MessageSender.SendVesselMessage(_dominantVessel, reason: "Crew boarded");
                        }
                    }
                    return coupled;
                    }
                    finally { VesselCoupleSystem.Singleton.IgnoreEvents = previousIgnore; }
                    }
                }
            }

            return false;
        }

        private static void AfterCouplingEvent()
        {
            if (_activeVesselIsWeakVessel)
            {
                if (_dominantVessel)
                {
                    FlightGlobals.ForceSetActiveVessel(_dominantVessel);
                    FlightInputHandler.SetNeutralControls();
                }
            }

            if (_activeVesselIsDominantVessel && _dominantVessel)
            {
                _dominantVessel.MakeActive();
                FlightInputHandler.SetNeutralControls();
            }
        }
    }
}
