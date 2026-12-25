using HarmonyLib;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// KSP puts a landed craft onto what it finds below when the craft leaves its rails, and does not say what that was.
    /// </summary>
    [HarmonyPatch(typeof(Vessel), "CheckGroundCollision")]
    internal static class GroundCheck
    {
        private static void Prefix(Vessel __instance, out Vector3d __state) => __state = __instance.vesselTransform.position - __instance.mainBody.position;

        private static void Postfix(Vessel __instance, Vector3d __state, RaycastHit ___groundCollisionHit)
        {
            var up = (__instance.vesselTransform.position - __instance.mainBody.position).magnitude - __state.magnitude;
            var hit = ___groundCollisionHit.collider;
            Debug.Log($"[Harness]: {__instance.id} leaves its rails and moves {up:F2} m up: altitude {__state.magnitude - __instance.mainBody.Radius:F2}, KSP's {__instance.altitude:F2}, " +
                $"{__instance.situation}, {__instance.heightFromTerrain:F2} m above {(__instance.objectUnderVessel ? __instance.objectUnderVessel.name : "nothing")}, " +
                $"from above {(hit ? hit.name : "nothing")} at {___groundCollisionHit.distance:F2} m");
        }
    }
}
