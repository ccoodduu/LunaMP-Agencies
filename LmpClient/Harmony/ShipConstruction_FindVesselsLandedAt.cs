using System.Collections.Generic;
using HarmonyLib;
using LmpClient.Systems.Agency;
using LmpClient.Systems.Lock;
using LmpClient.Systems.Quicksave;
using LmpCommon.Enums;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// This harmony patch is intended to override the "FindVesselsLandedAt" that sometimes is called to check if there are vessels in a launch site
    /// We just remove the other controlled vessels from that check and set them correctly
    /// KSP recovers what a launch finds on the site, so a craft of another agency is not found either, and none that a player is
    /// coming back to after the server went back.
    /// KSP only compares names, and a base elsewhere has a runway too, so a craft that stands far from the site is not found.
    /// Kerbal Konstructs takes everything within 100 m, also what is parked beside the site.
    /// </summary>
    [HarmonyPatch(typeof(ShipConstruction))]
    [HarmonyPatch("FindVesselsLandedAt")]
    [HarmonyPatch(new[] { typeof(FlightState), typeof(string) })]
    public class ShipConstruction_FindVesselsLandedAt
    {
        [HarmonyPostfix]
        private static void PostfixFindVesselsLandedAt(string __1, List<ProtoVessel> __result)
        {
            if (MainSystem.NetworkState < ClientState.Connected) return;

            __result.RemoveAll(pv => LockSystem.LockQuery.ControlLockExists(pv.vesselID) || !AgencySystem.Singleton.CanControlVessel(pv.vesselID) ||
                                     QuicksaveSystem.Singleton.IsAwaited(pv.vesselID) || !IsOnSite(pv, __1));
        }

        private const double LongestSite = 5000;
        private const double InTheWay = 30;

        private static bool IsOnSite(ProtoVessel vessel, string site)
        {
            var isNamed = vessel.landedAt != null && vessel.landedAt.Contains(site);
            var facility = PSystemSetup.Instance ? PSystemSetup.Instance.GetSpaceCenterFacility(site) : null;
            var point = facility != null && facility.IsLaunchFacility() ? facility.GetSpawnPoint(site) : null;
            if (point == null || !facility.hostBody || vessel.orbitSnapShot == null) return isNamed;
            if (vessel.orbitSnapShot.ReferenceBodyIndex != facility.hostBody.flightGlobalsIndex) return false;

            var distance = Vector3d.Distance(facility.hostBody.GetWorldSurfacePosition(point.latitude, point.longitude, point.altitude),
                facility.hostBody.GetWorldSurfacePosition(vessel.latitude, vessel.longitude, point.altitude));
            //At a base the name says nothing: a rover keeps that of its launch when it drives away, and a craft that lands there gets none
            return KkLaunchSiteIntegration.IsKkSite(site) ? distance < InTheWay : isNamed && distance < LongestSite;
        }

        /// <summary>
        /// Kerbal Konstructs writes its own search over the code of KSP's when the main menu opens, and the patch above is gone.
        /// </summary>
        internal static void InstallForKerbalKonstructs(HarmonyLib.Harmony harmony)
        {
            var checks = AccessTools.TypeByName("KerbalKonstructs.Core.LaunchSiteChecks");
            if (checks == null) return;

            var search = AccessTools.Method(checks, "FindVesselsLandedAt2", new[] { typeof(FlightState), typeof(string) });
            if (search == null)
            {
                LunaLog.LogError("[LMP]: This version of Kerbal Konstructs is not known. Launching may recover craft of other players on the same site");
                return;
            }

            harmony.Patch(search, postfix: new HarmonyMethod(typeof(ShipConstruction_FindVesselsLandedAt), nameof(PostfixFindVesselsLandedAt)));
        }
    }
}
