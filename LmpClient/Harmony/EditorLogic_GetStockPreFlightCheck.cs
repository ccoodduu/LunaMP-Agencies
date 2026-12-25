using HarmonyLib;
using LmpClient.Systems.Agency;
using LmpCommon.Enums;
using PreFlightTests;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// KSP knows the limits for size and mass only for its own sites. A base of Kerbal Konstructs carries what the launch pad or the runway of
    /// the space center carries, or a new career would launch everything from there.
    /// </summary>
    [HarmonyPatch(typeof(EditorLogic))]
    [HarmonyPatch("GetStockPreFlightCheck")]
    public class EditorLogic_GetStockPreFlightCheck
    {
        [HarmonyPostfix]
        private static void PostfixGetStockPreFlightCheck(EditorLogic __instance, string __0, PreFlightCheck __result)
        {
            if (MainSystem.NetworkState < ClientState.Connected || !KkLaunchSiteIntegration.IsKkSite(__0)) return;

            var isPad = EditorDriver.editorFacility == EditorFacility.VAB;
            var likeIt = isPad ? SpaceCenterFacility.LaunchPad : SpaceCenterFacility.Runway;
            var level = ScenarioUpgradeableFacilities.GetFacilityLevel(likeIt);
            __result.AddTest(new CraftWithinSizeLimits(__instance.ship, likeIt, GameVariables.Instance.GetCraftSizeLimit(level, isPad)));
            __result.AddTest(new CraftWithinMassLimits(__instance.ship, likeIt, GameVariables.Instance.GetCraftMassLimit(level, isPad)));
        }
    }
}
