using HarmonyLib;
using LmpClient.Systems.KerbalSys;
using LmpClient.Systems.Status;
using LmpCommon.Enums;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// The crew belongs to this player from the click on. Without anybody for the craft there is no launch, and nothing has happened yet. Another
    /// patch can refuse the launch, too, or do it later.
    /// </summary>
    [HarmonyPatch(typeof(FlightDriver), nameof(FlightDriver.StartWithNewLaunch))]
    public class FlightDriver_StartWithNewLaunch
    {
        /// <summary>Before the launch is remembered, see <see cref="FlightDriver_RememberLaunch"/></summary>
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First + 1)]
        private static bool PrefixStartWithNewLaunch(string fullFilePath, VesselCrewManifest manifest) =>
            MainSystem.NetworkState < ClientState.Running || LaunchCrew.ReplaceTaken(manifest, fullFilePath);

        /// <summary>Harmony leaves this out when a patch before it refused the launch. In a postfix, this version of Harmony cannot tell</summary>
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Last)]
        private static void LastPrefixStartWithNewLaunch(string launchSiteName, VesselCrewManifest manifest)
        {
            if (MainSystem.NetworkState < ClientState.Running) return;

            LaunchCrew.Claim(manifest);
            StatusSystem.Singleton.LaunchesFrom(launchSiteName);
        }
    }
}
