using HarmonyLib;
using LmpClient.Systems.KscWalk;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// Some doors have steps. There KSP would offer to climb them with the same key that enters the building.
    /// </summary>
    [HarmonyPatch(typeof(KerbalEVA))]
    [HarmonyPatch("FindClamberSrf")]
    public class KerbalEVA_FindClamberSrf
    {
        [HarmonyPrefix]
        private static bool PrefixFindClamberSrf(KerbalEVA __instance, ref bool __result)
        {
            if (!KscBuildingSystem.Singleton.AsksToEnter || __instance.vessel != FlightGlobals.ActiveVessel) return true;

            __result = false;
            return false;
        }
    }
}
