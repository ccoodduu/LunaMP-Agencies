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

        /// <summary>
        /// KSP lets a part explode after this, and does not say what it hit.
        /// </summary>
        [HarmonyPatch(typeof(Part), "HandleCollision")]
        private static class Crash
        {
            private static void Prefix(Part __instance, Collision c)
            {
                if (!c.rigidbody || !__instance.rb || c.relativeVelocity.magnitude < __instance.crashTolerance) return;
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
