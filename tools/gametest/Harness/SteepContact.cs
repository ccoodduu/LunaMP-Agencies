using System.Globalization;
using HarmonyLib;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// steep &lt;seconds&gt;: for so long KSP believes that the active kerbal touches a wall in every step of the physics.
    /// </summary>
    [HarmonyPatch(typeof(KerbalEVA), "FixedUpdate")]
    internal static class SteepContact
    {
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
}
