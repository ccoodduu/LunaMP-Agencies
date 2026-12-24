using System.Collections.Generic;
using HarmonyLib;
using LmpClient.Systems.Agency;
using LmpClient.Systems.Lock;
using LmpCommon.Enums;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// This harmony patch is intended to override the "FindVesselsLandedAt" that sometimes is called to check if there are vessels in a launch site
    /// We just remove the other controlled vessels from that check and set them correctly
    /// KSP recovers what a launch finds on the site, and that pays the player who launches. So a craft of another agency is not found either.
    /// </summary>
    [HarmonyPatch(typeof(ShipConstruction))]
    [HarmonyPatch("FindVesselsLandedAt")]
    [HarmonyPatch(new[] { typeof(FlightState), typeof(string) })]
    public class ShipConstruction_FindVesselsLandedAt
    {
        private static readonly List<ProtoVessel> ProtoVesselsToRemove = new List<ProtoVessel>();

        [HarmonyPostfix]
        private static void PostfixFindVesselsLandedAt(List<ProtoVessel> __result)
        {
            if (MainSystem.NetworkState < ClientState.Connected) return;

            __result.RemoveAll(pv => LockSystem.LockQuery.ControlLockExists(pv.vesselID) || !AgencySystem.Singleton.CanControlVessel(pv.vesselID));
        }
    }
}
