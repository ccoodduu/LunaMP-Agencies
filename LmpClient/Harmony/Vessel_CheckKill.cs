using HarmonyLib;
using LmpClient.Extensions;
using LmpClient.Systems.VesselPositionSys;
using LmpClient.Systems.VesselRemoveSys;
using LmpClient.Systems.Warp;
using LmpCommon.Enums;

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

            //KSP does nothing with a vessel on the ground, so do not look at the crew of each one there
            if (__instance != FlightGlobals.ActiveVessel && !__instance.LandedOrSplashed && !VesselRemoveSystem.DecidesAbout(__instance))
                return false;

            //The vessel have updates queued as it was left there by a player in a future subspace
            if (VesselPositionSystem.Singleton.VesselHavePositionUpdatesQueued(__instance.id))
                return false;

            return true;
        }
    }
}
