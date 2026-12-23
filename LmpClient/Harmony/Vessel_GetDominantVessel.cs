using HarmonyLib;
using LmpCommon.Enums;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// This harmony patch is intended to let the games of two players who dock choose the same vessel as the one that remains. KSP
    /// takes the heavier one when both have the same type, but the fuel differs a bit between the games
    /// </summary>
    [HarmonyPatch(typeof(Vessel))]
    [HarmonyPatch("GetDominantVessel")]
    public class Vessel_GetDominantVessel
    {
        [HarmonyPostfix]
        private static void PostfixGetDominantVessel(Vessel v1, Vessel v2, ref Vessel __result)
        {
            if (MainSystem.NetworkState < ClientState.Connected || v1.vesselType != v2.vesselType) return;

            var order = v1.parts.Count.CompareTo(v2.parts.Count);
            if (order == 0) order = v1.id.CompareTo(v2.id);
            __result = order > 0 ? v1 : v2;
        }
    }
}
