using LmpCommon.Maneuvers;
using LmpCommon.Message.Data.Vessel;
using LunaConfigNode.CfgNode;
using System;
using System.Threading.Tasks;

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

            var plan = FlightPlanNode(message.Maneuvers);
            _ = Task.Run(() =>
            {
                lock (global::Server.Agency.AgencyVesselMap.TransactionGate)
                lock (Semaphore.GetOrAdd(vesselId, new object()))
                {
                    if (global::Server.Agency.AgencyVesselMap.CanApplyEpoch(vesselId, ownershipEpoch) && VesselStoreSystem.CurrentVessels.TryGetValue(vesselId, out var vessel))
                        vessel.FlightPlan = plan;
                }
            });
        }

        /// <summary>
        /// KSP empties the plan when a scene ends and fills it node by node when a vessel opens. A vessel that is sent then has a wrong one.
        /// </summary>
        internal static void KeepFlightPlan(Guid vesselId, Classes.Vessel received)
        {
            if (VesselStoreSystem.CurrentVessels.TryGetValue(vesselId, out var stored)) received.FlightPlan = stored.FlightPlan;
        }

        private static ConfigNode FlightPlanNode(PlannedManeuver[] maneuvers)
        {
            var plan = new ConfigNode("FLIGHTPLAN", null);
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
