using HarmonyLib;
using LmpClient.Systems.Warp;
using LmpCommon.Enums;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// This harmony patch is intended to disable pausing while in LMP
    /// </summary>
    [HarmonyPatch(typeof(FlightDriver))]
    [HarmonyPatch("SetPause")]
    public class FlightDriver_SetPause
    {
        [HarmonyPrefix]
        private static bool PrefixSetPause(bool pauseState, bool postScreenMessage)
        {
            if (MainSystem.NetworkState < ClientState.Connected) return true;

            //Only going back to a quicksave pauses the game, and then only that ends the pause
            var warp = WarpSystem.Singleton.SharedWarp;
            return warp.Applying || !pauseState && !warp.StandsStill;
        }
    }
}
