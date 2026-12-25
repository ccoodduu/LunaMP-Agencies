using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// steep &lt;seconds&gt;: for so long KSP believes that the active kerbal touches a wall in every step of the physics.
    /// </summary>
    [HarmonyPatch]
    internal static class SteepContact
    {
        /// <summary>KSP decides in Update whether the kerbal has landed, after the physics told it of the real ground.</summary>
        private static IEnumerable<MethodBase> TargetMethods() => new[] { "Update", "FixedUpdate" }.Select(name => (MethodBase)AccessTools.Method(typeof(KerbalEVA), name));

        private static float _until;

        public static object Start(string[] args)
        {
            _until = Time.fixedTime + float.Parse(args[0], CultureInfo.InvariantCulture);
            return null;
        }

        private static void Prefix(KerbalEVA __instance, ref Vector3 ___lastCollisionNormal, ref double ___lastCollisionTime)
        {
            if (Time.fixedTime > _until || __instance.vessel != FlightGlobals.ActiveVessel) return;
            ___lastCollisionNormal = __instance.vessel.north;
            ___lastCollisionTime = Planetarium.GetUniversalTime();
        }
    }

    /// <summary>
    /// KSP does not say what a kerbal touched when it cannot land.
    /// </summary>
    [HarmonyPatch(typeof(KerbalEVA), "OnCollisionEnter")]
    internal static class SteepContactLog
    {
        private static void Postfix(KerbalEVA __instance, Collision c, Vector3 ___lastCollisionNormal)
        {
            if (__instance.vessel != FlightGlobals.ActiveVessel || __instance.vessel.packed || __instance.fsm.CurrentState != __instance.st_idle_fl) return;
            var flat = Mathf.Abs(Vector3.Dot(__instance.vessel.upAxis, ___lastCollisionNormal));
            if (flat <= 0.4f) Debug.Log($"[Harness]: a falling kerbal touches {c.transform.root.name}/{c.collider.name}, layer {c.gameObject.layer}, which is steep: {flat:F2}");
        }
    }
}
