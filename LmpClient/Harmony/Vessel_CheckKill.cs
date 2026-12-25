using HarmonyLib;
using LmpClient.Extensions;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselPositionSys;
using LmpClient.Systems.Warp;
using LmpCommon.Enums;
using System;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// This harmony patch is intended to avoid run the kill checks in vessels that are immortal
    /// </summary>
    [HarmonyPatch(typeof(Vessel))]
    [HarmonyPatch("CheckKill")]
    public class Vessel_CheckKill
    {
        [HarmonyPrefix]
        private static bool PrefixCheckKill(Vessel __instance)
        {
            if (MainSystem.NetworkState < ClientState.Connected || !__instance) return true;

            //All vessels are on rails until their players are back from a quicksave, also in dense air
            if (WarpSystem.Singleton.SharedWarp.StandsStill)
                return false;

            if (__instance.IsImmortal())
                return false;

            //Only the game that updates a vessel knows where it is. A new one can arrive before its locks. When nobody updates it, KSP looks
            //again in the game of the next player who flies or opens the tracking station, because that one gets the lock
            if (__instance != FlightGlobals.ActiveVessel && !IsOurs(__instance.id))
                return false;

            //The vessel have updates queued as it was left there by a player in a future subspace
            if (VesselPositionSystem.Singleton.VesselHavePositionUpdatesQueued(__instance.id))
                return false;

            return true;
        }

        private static bool IsOurs(Guid vesselId) =>
            LockSystem.LockQuery.UnloadedUpdateLockBelongsToPlayer(vesselId, SettingsSystem.CurrentSettings.PlayerName) ||
            LockSystem.LockQuery.UpdateLockBelongsToPlayer(vesselId, SettingsSystem.CurrentSettings.PlayerName);
    }
}
