using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LmpClient.Systems.VesselPositionSys;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// Writes to the log of the game what it knew when something happened that must not happen. A scenario only sees the result.
    /// </summary>
    internal static class Watches
    {
        /// <summary>
        /// KSP would open a docked port now. The log tells what the game knew about the two ports.
        /// </summary>
        [HarmonyPatch(typeof(ModuleDockingNode), "NodeIsTooFar")]
        private static class PortsApart
        {
            private static float _last = -1;

            [HarmonyPriority(Priority.First)]
            private static void Postfix(ModuleDockingNode __instance, bool __result)
            {
                if (!__result || __instance.fsm.CurrentState != __instance.st_docked_dockee || Time.realtimeSinceStartup < _last + 1) return;
                _last = Time.realtimeSinceStartup;
                Part port = __instance.part, other = __instance.otherNode ? __instance.otherNode.part : null;
                Debug.Log($"[Harness]: Port {port.flightID} is docked and too far from {(other ? other.flightID : 0)}: " + (!other ? "" :
                    $"{Vector3.Distance(__instance.nodeTransform.position, __instance.otherNode.nodeTransform.position)} m, by design " +
                    $"{Vector3.Distance(port.orgPos, other.orgPos)} m between the parts, {Vector3.Distance(port.partTransform.position, other.partTransform.position)} m now, " +
                    $"joined {port.parent == other || other.parent == port}, vessels {port.vessel.id} {other.vessel.id}, packed {port.packed} {other.packed}, " +
                    $"velocity {(port.rb.velocity - other.rb.velocity).magnitude} m/s, last frame {Time.unscaledDeltaTime} s"));
            }
        }

        private static readonly Queue<string> Steps = new Queue<string>();

        /// <summary>
        /// Remembers the last two seconds of our vessel and another one whose docking ports are close.
        /// </summary>
        internal static void Approach()
        {
            var own = HighLogic.LoadedSceneIsFlight ? FlightGlobals.ActiveVessel : null;
            var pairs = !own || own.packed ? null : FlightGlobals.VesselsLoaded.Where(v => v != own && !v.packed)
                .SelectMany(v => v.FindPartModulesImplementing<ModuleDockingNode>())
                .SelectMany(p => own.FindPartModulesImplementing<ModuleDockingNode>().Select(o => new { Own = o, Other = p }))
                .OrderBy(p => (p.Own.nodeTransform.position - p.Other.nodeTransform.position).sqrMagnitude);
            var near = pairs?.FirstOrDefault();
            if (near == null || (near.Own.nodeTransform.position - near.Other.nodeTransform.position).magnitude > 2)
            {
                Steps.Clear();
                return;
            }

            var port = near.Other.nodeTransform;
            var gap = near.Own.nodeTransform.position - port.position;
            var speed = near.Own.part.rb.velocity - near.Other.part.rb.velocity;
            var ahead = Vector3.Dot(gap, port.forward);
            var shift = VesselPositionSystem.CurrentVesselUpdate.TryGetValue(near.Other.vessel.id, out var shown) ? (shown.LocalCoM - near.Other.vessel.localCoM).magnitude : 0;
            Steps.Enqueue($"{Time.fixedTime:F2}: gap {ahead * 1000:F0} mm, beside {(gap - ahead * port.forward).magnitude * 1000:F0} mm, " +
                $"tilt {Vector3.Angle(near.Own.nodeTransform.forward, -port.forward):F1}, speed {Vector3.Dot(speed, port.forward):F2} m/s, across " +
                $"{Vector3.ProjectOnPlane(speed, port.forward).magnitude:F2}, other's place {port.position.x:F3} {port.position.y:F3} {port.position.z:F3} " +
                $"speed {near.Other.part.rb.velocity.x:F2} {near.Other.part.rb.velocity.y:F2} {near.Other.part.rb.velocity.z:F2}, {near.Own.fsm.currentStateName}, center of mass {shift * 1000:F0} mm from ours");
            if (Steps.Count > 100) Steps.Dequeue();
        }

        /// <summary>
        /// KSP lets a part explode after this, and does not say what it hit.
        /// </summary>
        [HarmonyPatch(typeof(Part), "HandleCollision")]
        private static class Crash
        {
            private static void Prefix(Part __instance, Collision c)
            {
                if (!c.rigidbody || !__instance.rb || c.relativeVelocity.magnitude < __instance.crashTolerance) return;
                if (Steps.Count > 0) Debug.Log("[Harness]: The ports before\n" + string.Join("\n", Steps.ToArray()));
                Steps.Clear();
                var other = c.rigidbody.GetComponent<Part>();
                Debug.Log($"[Harness]: {__instance.partInfo.name} of {__instance.vessel.id} hits {(other ? $"{other.partInfo.name} of {other.vessel.id}" : c.collider.name)} " +
                    $"with {c.relativeVelocity.magnitude} m/s and breaks at {__instance.crashTolerance}. Velocities {__instance.rb.velocity} and {c.rigidbody.velocity}");
            }
        }

        /// <summary>
        /// A vessel without a place counts as one that has left its planet, and breaks when its physics start.
        /// </summary>
        [HarmonyPatch(typeof(OrbitDriver), "updateFromParameters", typeof(bool))]
        private static class NoPlace
        {
            private static float _last = -1;

            private static void Prefix(OrbitDriver __instance, out string __state) =>
                __state = __instance.vessel && Time.realtimeSinceStartup > _last + 1 ? Text(__instance.orbit) : null;

            private static void Postfix(OrbitDriver __instance, string __state)
            {
                if (__state == null || !double.IsNaN(__instance.pos.x)) return;
                _last = Time.realtimeSinceStartup;
                var vessel = __instance.vessel;
                VesselPositionSystem.CurrentVesselUpdate.TryGetValue(vessel.id, out var update);
                Debug.Log($"[Harness]: Vessel {vessel.id} has no place: {__state}, UT {Planetarium.GetUniversalTime()}, center {vessel.CoMD}, " +
                    $"received {Text(update?.KspOrbit)}, then {Text(update?.Target?.KspOrbit)}\n{System.Environment.StackTrace}");
            }

            private static string Text(Orbit orbit) => orbit == null ? "nothing" :
                $"(inc {orbit.inclination} e {orbit.eccentricity} sma {orbit.semiMajorAxis} lan {orbit.LAN} w {orbit.argumentOfPeriapsis} " +
                $"m {orbit.meanAnomalyAtEpoch} epoch {orbit.epoch} around {orbit.referenceBody?.bodyName})";
        }
    }
}
