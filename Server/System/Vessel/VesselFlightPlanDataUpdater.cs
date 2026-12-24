using LmpCommon.Maneuvers;
using LmpCommon.Message.Data.Vessel;
using LunaConfigNode.CfgNode;
using System;

namespace Server.System.Vessel
{
    public partial class VesselDataUpdater
    {
        /// <summary>
        /// The plan is saved with the vessel, for players who join later and for the pilot who comes back.
        /// </summary>
        public static void WriteFlightPlanDataToFile(VesselFlightPlanMsgData message)
        {
            var ownershipEpoch = global::Server.Agency.AgencyVesselMap.CaptureEpoch();
            var vesselId = message.VesselId;
            if (VesselContext.RemovedVessels.ContainsKey(vesselId)) return;

            // Not in a task, like the rest: two plans must not change places.
            lock (global::Server.Agency.AgencyVesselMap.TransactionGate)
            lock (Semaphore.GetOrAdd(vesselId, new object()))
            {
                if (global::Server.Agency.AgencyVesselMap.CanApplyEpoch(vesselId, ownershipEpoch) && VesselStoreSystem.CurrentVessels.TryGetValue(vesselId, out var vessel))
                    vessel.FlightPlan = FlightPlanNode(message.Maneuvers);
            }
        }

        /// <summary>
        /// KSP empties the plan when a scene ends and fills it node by node when a vessel opens. A vessel that is sent then has a wrong one.
        /// True when the received vessel had another plan.
        /// </summary>
        internal static bool KeepFlightPlan(Guid vesselId, Classes.Vessel received)
        {
            if (!VesselStoreSystem.CurrentVessels.TryGetValue(vesselId, out var stored) || stored.FlightPlan == received.FlightPlan) return false;

            received.FlightPlan = stored.FlightPlan;
            return true;
        }

        private static ConfigNode FlightPlanNode(PlannedManeuver[] maneuvers)
        {
            // Without a parent it would be written without its name.
            var plan = new ConfigNode("FLIGHTPLAN", new ConfigNode(string.Empty, null));
            foreach (var maneuver in maneuvers)
            {
                var node = new ConfigNode(PlannedManeuver.NodeName, plan);
                node.CreateValue(new CfgNodeValue<string, string>(PlannedManeuver.TimeName, maneuver.TimeText));
                node.CreateValue(new CfgNodeValue<string, string>(PlannedManeuver.BurnName, maneuver.BurnText));
                plan.AddNode(node);
            }
            return plan;
        }
    }
}
