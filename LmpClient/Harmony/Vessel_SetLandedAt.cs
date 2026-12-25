using HarmonyLib;
using LmpClient.Systems.Agency;
using LmpCommon.Enums;
using UnityEngine;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// A base of Kerbal Konstructs has launch pads and runways of KSP's own, and on them KSP takes a craft for one at the space center: the next launch
    /// from there would recover it, and the server would clean it up.
    /// </summary>
    [HarmonyPatch(typeof(Vessel))]
    [HarmonyPatch("SetLandedAt")]
    public class Vessel_SetLandedAt
    {
        [HarmonyPrefix]
        private static bool PrefixSetLandedAt(GameObject gO) =>
            MainSystem.NetworkState < ClientState.Connected || !KkLaunchSiteIntegration.IsInstalled || !gO || !gO.GetComponent("KKMouseUtility");
    }
}
