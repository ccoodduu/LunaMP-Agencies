using HarmonyLib;
using LmpClient.Events;
using System;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// This harmony patch is intended to trigger an event when boarding a vessel
    /// </summary>
    [HarmonyPatch(typeof(KerbalEVA))]
    [HarmonyPatch("proceedAndBoard")]
    public class KerbalEVA_proceedAndBoard
    {
        private static Guid kerbalVesselId = Guid.Empty;
        private static string kerbalName;

        /// <summary>
        /// KSP destroys the vessel of the kerbal while it boards. That is no loss that the others have to hear of
        /// </summary>
        internal static bool IsBoarding(Guid vesselId) => vesselId == kerbalVesselId;

        [HarmonyPrefix]
        private static void PrefixProceedAndBoard(KerbalEVA __instance)
        {
            kerbalVesselId = __instance.vessel.id;
            kerbalName = __instance.vessel.name;
        }

        [HarmonyPostfix]
        private static void PostfixProceedAndBoard(KerbalEVA __instance, Part p)
        {
            // With paid designs another patch can refuse. The kerbal is still outside then.
            if (__instance.part.protoModuleCrew.Count > 0) return;
            EvaEvent.onCrewEvaBoarded.Fire(kerbalVesselId, kerbalName, p.vessel);
        }

        /// <summary>
        /// After a common quicksave the same vessel can be outside again, and die there
        /// </summary>
        [HarmonyFinalizer]
        private static void FinalizerProceedAndBoard() => kerbalVesselId = Guid.Empty;
    }
}
