using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using LmpClient.Systems.PlayerColorSys;
using LmpClient.Systems.VesselFlightPlanSys;
using LmpClient.Systems.VesselProtoSys;
using LmpCommon.Maneuvers;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// Maneuver nodes: those of the own vessel, and what the map shows of others.
    /// </summary>
    internal static class PlanCommands
    {
        private static int _plansSent, _vesselsSent;

        /// <summary>
        /// add, seconds from now, radial, normal, prograde | change, number of the node, prograde | drag, seconds: changes the first node
        /// in every frame, as the mouse does | clear | save, seconds from now, prograde: without KSP's nodes, which an agency at its start does
        /// not have
        /// </summary>
        public static object Plan(string[] args)
        {
            if (args[0] == "save")
            {
                VesselPlan.Set(FlightGlobals.ActiveVessel, new[] { new PlannedManeuver(Planetarium.GetUniversalTime() + Number(args[1]), 0, 0, Number(args[2])) });
                return null;
            }

            var solver = FlightGlobals.ActiveVessel.patchedConicSolver;
            switch (args[0])
            {
                case "add":
                    var node = solver.AddManeuverNode(Planetarium.GetUniversalTime() + Number(args[1]));
                    node.OnGizmoUpdated(new Vector3d(Number(args[2]), Number(args[3]), Number(args[4])), node.UT);
                    break;
                case "change":
                    var changed = solver.maneuverNodes[int.Parse(args[1])];
                    changed.OnGizmoUpdated(new Vector3d(changed.DeltaV.x, changed.DeltaV.y, Number(args[2])), changed.UT);
                    break;
                case "drag":
                    _plansSent = _vesselsSent = 0;
                    FlightGlobals.ActiveVessel.StartCoroutine(Drag(solver.maneuverNodes[0], (float)Number(args[1])));
                    break;
                case "clear":
                    while (solver.maneuverNodes.Count > 0) solver.maneuverNodes[0].RemoveSelf();
                    break;
            }

            return null;
        }

        private static IEnumerator Drag(ManeuverNode node, float seconds)
        {
            for (var end = Time.realtimeSinceStartup + seconds; Time.realtimeSinceStartup < end;)
            {
                node.OnGizmoUpdated(node.DeltaV + new Vector3d(0, 0, 0.5), node.UT + 0.25);
                yield return null;
            }
        }

        /// <summary>
        /// Targets a vessel or a planet like a click on the map, or none. Then KSP gives a vessel a solver.
        /// </summary>
        public static object Target(string[] args)
        {
            FlightGlobals.fetch.SetVesselTarget(args[0] == "none" ? null : (ITargetable)FlightGlobals.Bodies.Find(b => b.name == args[0]) ?? VesselCommands.Find(args[0]), true);
            return null;
        }

        /// <summary>
        /// Optional: how far away the camera is. The radius of Kerbin is 100.
        /// </summary>
        public static object Map(string[] args)
        {
            if (bool.Parse(args[0])) MapView.EnterMapView();
            else MapView.ExitMapView();
            if (args.Length > 1) MapView.MapCamera.SetDistance((float)Number(args[1]));
            return null;
        }

        public static object State() => new Dictionary<string, object>
        {
            ["color"] = Describe(PlayerColorSystem.Singleton.GetPlayerColor(LmpClient.Systems.SettingsSys.SettingsSystem.CurrentSettings.PlayerName)),
            ["plansSent"] = _plansSent,
            ["vesselsSent"] = _vesselsSent,
            ["mayEdit"] = InputLockManager.IsUnlocked(ControlTypes.MANNODE_ADDEDIT),
            ["target"] = HighLogic.LoadedSceneIsFlight && FlightGlobals.fetch.VesselTarget is Vessel target
                ? $"{(target.PatchedConicsAttached ? "solver" : "no solver")}, {target.orbitDriver.updateMode}" : null,
            // KSP's own nodes: those of the vessel in which the player is
            ["nodes"] = HighLogic.LoadedSceneIsFlight && FlightGlobals.ActiveVessel?.patchedConicSolver
                ? FlightGlobals.ActiveVessel.patchedConicSolver.maneuverNodes.Select(n => Describe(n.UT, n.DeltaV.x, n.DeltaV.y, n.DeltaV.z)).ToList() : null,
            ["paths"] = HighLogic.LoadedSceneIsFlight && FlightGlobals.ActiveVessel?.patchedConicSolver
                ? FlightGlobals.ActiveVessel.patchedConicSolver.flightPlan.Skip(1).Select(Describe).ToList() : null,
            ["saved"] = FlightGlobals.Vessels.Where(v => v).ToDictionary(v => v.id.ToString(), v => VesselPlan.TryRead(v, out var plan)
                ? plan.Select(m => Describe(m.Time, m.Radial, m.Normal, m.Prograde)).ToList() : null),
            ["map"] = VesselFlightPlanSystem.Singleton.OnMap.Values.ToDictionary(p => p.Vessel.id.ToString(), p => new Dictionary<string, object>
            {
                ["color"] = Describe(p.Color),
                ["paths"] = p.Paths.Select(Describe).ToList(),
                ["captions"] = KSP.UI.Screens.Mapview.MapNode.AllMapNodes.Where(n => n.name.StartsWith($"LMP plan of {p.Vessel.id}"))
                    .Select(n => $"{n.VisualIconData.visible} {Caption(n)}").ToList(),
            }),
        };

        private static string Caption(KSP.UI.Screens.Mapview.MapNode node)
        {
            node.OnPointerEnter(null);
            node.NodeUpdate();
            var text = Traverse.Create(node).Field("textCaption").Property("text").GetValue<string>();
            node.OnPointerExit(null);
            return text;
        }

        private static double[] Describe(double time, double radial, double normal, double prograde) => new[] { time, radial, normal, prograde };
        private static float[] Describe(Color color) => new[] { color.r, color.g, color.b };

        private static Dictionary<string, object> Describe(Orbit orbit) => new Dictionary<string, object>
        {
            ["body"] = orbit.referenceBody.name,
            ["periapsis"] = orbit.PeA,
            ["apoapsis"] = orbit.eccentricity < 1 ? orbit.ApA : -1,
            ["inclination"] = orbit.inclination,
        };

        private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

        [HarmonyPatch(typeof(VesselFlightPlanMessageSender), nameof(VesselFlightPlanMessageSender.SendPlan))]
        private static class CountPlans
        {
            private static void Postfix() => _plansSent++;
        }

        [HarmonyPatch(typeof(VesselProtoMessageSender), nameof(VesselProtoMessageSender.SendVesselMessage), typeof(Vessel), typeof(bool), typeof(string))]
        private static class CountVessels
        {
            private static void Postfix() => _vesselsSent++;
        }
    }
}
