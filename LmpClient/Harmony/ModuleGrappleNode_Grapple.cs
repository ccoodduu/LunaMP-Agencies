using HarmonyLib;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselLockSys;
using LmpClient.VesselUtilities;
using LmpCommon.Enums;
using System;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// This harmony patch is intended to leave the claw to the player whose game updates its vessel. Otherwise it also grabs in the games
    /// of the others, at a place and time of their own
    /// </summary>
    [HarmonyPatch(typeof(ModuleGrappleNode))]
    [HarmonyPatch("FindContactParts")]
    public class ModuleGrappleNode_FindContactParts
    {
        [HarmonyPostfix]
        private static void PostfixFindContactParts(ModuleGrappleNode __instance, ref Part __result)
        {
            if (!__result || MainSystem.NetworkState < ClientState.Connected) return;

            if (VesselCommon.IsSpectating || !LockSystem.LockQuery.UpdateLockBelongsToPlayer(__instance.vessel.id, SettingsSystem.CurrentSettings.PlayerName))
                __result = null;
        }
    }

    /// <summary>
    /// This harmony patch is intended to keep our locks until the claw has joined the vessels. KSP switches to the vessel of the other
    /// player just before that, and then we would only watch
    /// </summary>
    [HarmonyPatch(typeof(ModuleGrappleNode))]
    [HarmonyPatch("Grapple")]
    public class ModuleGrappleNode_Grapple
    {
        [HarmonyPrefix]
        private static void PrefixGrapple() => VesselLockSystem.Singleton.IsGrabbing = true;

        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception)
        {
            VesselLockSystem.Singleton.FinishGrabbing();
            return __exception;
        }
    }
}
