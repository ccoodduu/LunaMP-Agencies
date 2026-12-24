using HarmonyLib;
using LmpClient.Systems.KerbalSys;
using LmpCommon.Enums;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// The crew belongs to this player from the click on. Another patch can refuse the launch, or do it later.
    /// </summary>
    [HarmonyPatch(typeof(FlightDriver), nameof(FlightDriver.StartWithNewLaunch))]
    public class FlightDriver_StartWithNewLaunch
    {
        [HarmonyPostfix]
        private static void PostfixStartWithNewLaunch(VesselCrewManifest manifest, bool __runOriginal)
        {
            if (__runOriginal && MainSystem.NetworkState >= ClientState.Running) LaunchCrew.Claim(manifest);
        }
    }
}
