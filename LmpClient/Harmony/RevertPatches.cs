using HarmonyLib;
using LmpClient.Systems.Revert;
using LmpCommon.Enums;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// Everything that starts a new craft ends here. Other patches can delay or refuse the launch, so this one comes first.
    /// </summary>
    [HarmonyPatch(typeof(FlightDriver), nameof(FlightDriver.StartWithNewLaunch))]
    public class FlightDriver_RememberLaunch
    {
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void PrefixStartWithNewLaunch(string fullFilePath, string missionFlagURL, string launchSiteName, VesselCrewManifest manifest) =>
            RevertSystem.Singleton.Launching(fullFilePath, missionFlagURL, launchSiteName, manifest);
    }

    [HarmonyPatch(typeof(FlightDriver), nameof(FlightDriver.RevertToLaunch))]
    public class FlightDriver_RevertToLaunch
    {
        [HarmonyPrefix]
        private static bool PrefixRevertToLaunch()
        {
            if (MainSystem.NetworkState < ClientState.Connected) return true;
            RevertSystem.Singleton.Ask(EditorFacility.None);
            return false;
        }
    }

    [HarmonyPatch(typeof(FlightDriver), nameof(FlightDriver.RevertToPrelaunch))]
    public class FlightDriver_RevertToPrelaunch
    {
        [HarmonyPrefix]
        private static bool PrefixRevertToPrelaunch(EditorFacility facility)
        {
            if (MainSystem.NetworkState < ClientState.Connected) return true;
            RevertSystem.Singleton.Ask(facility);
            return false;
        }
    }
}
