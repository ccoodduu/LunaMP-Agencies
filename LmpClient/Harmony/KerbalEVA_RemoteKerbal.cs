using HarmonyLib;
using LmpClient.Extensions;
using LmpClient.Systems.VesselEvaSys;
using System.Collections.Generic;
using System.Reflection;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// Finds out whether we or another player moves a kerbal on EVA. KSP's code only runs for our own.
    /// </summary>
    [HarmonyPatch(typeof(KerbalEVA))]
    [HarmonyPatch("Update")]
    public class KerbalEVA_Update
    {
        [HarmonyPrefix]
        private static bool PrefixUpdate(KerbalEVA __instance)
        {
            if (!__instance.Ready || !__instance.vessel) return true;
            // The flight ends, for example because the connection is lost, and KSP cannot tell where up is.
            if (!FlightGlobals.ActiveVessel) return !RemoteKerbal.Shows(__instance);

            var movedByOther = __instance.vessel.isEVA && __instance.vessel.IsImmortal();
            if (movedByOther != RemoteKerbal.Shows(__instance))
            {
                if (movedByOther) RemoteKerbal.TakeOver(__instance);
                else __instance.GetComponent<RemoteKerbal>().HandBack();
            }

            return !movedByOther;
        }
    }

    /// <summary>
    /// The rest of KSP's code that moves a kerbal on EVA, or lets it fall over when our vessel touches it.
    /// </summary>
    [HarmonyPatch]
    public class KerbalEVA_StandStill
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            AccessTools.Method(typeof(KerbalEVA), "FixedUpdate"),
            AccessTools.Method(typeof(KerbalEVA), "LateUpdate"),
            AccessTools.Method(typeof(KerbalEVA), "OnCollisionEnter")
        };

        [HarmonyPrefix]
        private static bool PrefixStandStill(KerbalEVA __instance) => !RemoteKerbal.Shows(__instance);
    }

    /// <summary>
    /// The parachute asks the state machine, which stands still. The player who moves the kerbal has already opened it.
    /// </summary>
    [HarmonyPatch(typeof(KerbalEVA))]
    [HarmonyPatch("IsKerbalInStateAbleToDeployParachute")]
    public class KerbalEVA_IsKerbalInStateAbleToDeployParachute
    {
        [HarmonyPostfix]
        private static void PostfixIsAble(KerbalEVA __instance, ref bool __result) => __result |= RemoteKerbal.Shows(__instance);
    }
}
