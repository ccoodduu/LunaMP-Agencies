using HarmonyLib;
using LmpCommon.Maneuvers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace LmpClient.Systems.VesselFlightPlanSys
{
    /// <summary>
    /// Reads and changes the maneuver nodes of a vessel. The active vessel, the target and the one selected in the tracking station have
    /// KSP's solver with real nodes. All others only have the plan as it is saved.
    /// </summary>
    public static class VesselPlan
    {
        private sealed class ReadyAt
        {
            public int Frame;
        }

        private static readonly ConditionalWeakTable<PatchedConicSolver, ReadyAt> Solvers = new ConditionalWeakTable<PatchedConicSolver, ReadyAt>();

        private static readonly AccessTools.FieldRef<PatchedConicSolver, List<ManeuverNode>> SavedNodes =
            AccessTools.FieldRefAccess<PatchedConicSolver, List<ManeuverNode>>("flightPlanLoadList");

        /// <summary>
        /// False while KSP still loads the nodes
        /// </summary>
        public static bool TryRead(Vessel vessel, out PlannedManeuver[] plan)
        {
            plan = null;
            if (!HasSolver(vessel)) plan = Read(vessel.flightPlanNode);
            else if (IsLoaded(vessel.patchedConicSolver)) plan = Read(vessel.patchedConicSolver);
            return plan != null;
        }

        public static void Set(Vessel vessel, PlannedManeuver[] plan)
        {
            if (!PlannedManeuver.AreSame(Read(vessel.flightPlanNode), plan)) vessel.flightPlanNode = Write(plan);
            if (vessel.protoVessel != null && !PlannedManeuver.AreSame(Read(vessel.protoVessel.flightPlan), plan)) vessel.protoVessel.flightPlan = Write(plan);
            if (HasSolver(vessel) && IsLoaded(vessel.patchedConicSolver) && Calculates(vessel.patchedConicSolver) &&
                !PlannedManeuver.AreSame(Read(vessel.patchedConicSolver), plan)) Set(vessel.patchedConicSolver, plan);
        }

        private static bool HasSolver(Vessel vessel) => vessel.PatchedConicsAttached && vessel.patchedConicSolver;

        /// <summary>
        /// KSP adds one saved node per frame.
        /// </summary>
        private static bool IsLoaded(PatchedConicSolver solver) =>
            Time.frameCount > Solvers.GetValue(solver, s => new ReadyAt { Frame = Time.frameCount + SavedNodes(s).Count + 1 }).Frame;

        /// <summary>
        /// KSP calculates nothing for a craft that stands on the ground on rails, and removes a node of the past from it as soon as it is added.
        /// </summary>
        private static bool Calculates(PatchedConicSolver solver) => solver.obtDriver.updateMode != OrbitDriver.UpdateMode.IDLE && solver.patches[0].activePatch;

        private static PlannedManeuver[] Read(PatchedConicSolver solver) => solver.maneuverNodes
            .Select(n => new PlannedManeuver(n.UT, n.DeltaV.x, n.DeltaV.y, n.DeltaV.z)).Where(m => m.IsFinite).OrderBy(m => m.Time)
            .Take(PlannedManeuver.MaxCount).ToArray();

        private static PlannedManeuver[] Read(ConfigNode saved) => saved == null ? new PlannedManeuver[0] : saved.GetNodes(PlannedManeuver.NodeName)
            .Select(n => new PlannedManeuver(n.GetValue(PlannedManeuver.TimeName), n.GetValue(PlannedManeuver.BurnName))).OrderBy(m => m.Time).ToArray();

        private static ConfigNode Write(PlannedManeuver[] plan)
        {
            var saved = new ConfigNode("FLIGHTPLAN");
            foreach (var maneuver in plan)
            {
                var node = saved.AddNode(PlannedManeuver.NodeName);
                node.AddValue(PlannedManeuver.TimeName, maneuver.TimeText);
                node.AddValue(PlannedManeuver.BurnName, maneuver.BurnText);
            }
            return saved;
        }

        private static void Set(PatchedConicSolver solver, PlannedManeuver[] plan)
        {
            var nodes = solver.maneuverNodes;
            while (nodes.Count > plan.Length) nodes[nodes.Count - 1].RemoveSelf();
            // Each one once, because KSP may refuse it.
            foreach (var missing in plan.Skip(nodes.Count).ToList()) solver.AddManeuverNode(missing.Time);
            for (var i = 0; i < Math.Min(nodes.Count, plan.Length); i++)
            {
                nodes[i].DetachGizmo();
                nodes[i].UT = plan[i].Time;
                nodes[i].DeltaV = new Vector3d(plan[i].Radial, plan[i].Normal, plan[i].Prograde);
            }
            solver.UpdateFlightPlan();
        }
    }
}
