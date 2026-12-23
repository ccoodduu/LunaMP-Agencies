using HarmonyLib;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.VesselUtilities;
using LmpCommon.Enums;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// This harmony patch is intended to leave the docking to the players who fly the vessels. Otherwise the ports on the screen
    /// of somebody who only watches also dock, without joining the parts, and stay in that state after the vessels separate
    /// </summary>
    [HarmonyPatch(typeof(ModuleDockingNode))]
    [HarmonyPatch("FindNodeApproaches")]
    public class ModuleDockingNode_FindNodeApproaches
    {
        [HarmonyPostfix]
        private static void PostfixFindNodeApproaches(ModuleDockingNode __instance, ref ModuleDockingNode __result)
        {
            if (MainSystem.NetworkState < ClientState.Connected) return;

            var mustStayApart = UndockedPorts.MustStayApart(__instance, __result);
            if (!__result) return;

            var player = SettingsSystem.CurrentSettings.PlayerName;
            if (mustStayApart || VesselCommon.IsSpectating ||
                !LockSystem.LockQuery.UpdateLockBelongsToPlayer(__instance.vessel.id, player) &&
                !LockSystem.LockQuery.UpdateLockBelongsToPlayer(__result.vessel.id, player))
                __result = null;
        }
    }
}
