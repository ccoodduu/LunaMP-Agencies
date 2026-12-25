using HarmonyLib;
using KSP.UI.Screens;
using LmpClient.Localization;
using LmpClient.VesselUtilities;
using LmpCommon.Enums;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// A craft that stands at a base which is missing in this game stays on rails, see <see cref="MissingBases"/>
    /// </summary>
    [HarmonyPatch(typeof(Vessel), "GoOffRails")]
    public class MissingBase_GoOffRails
    {
        [HarmonyPrefix]
        private static bool PrefixGoOffRails(Vessel __instance)
        {
            if (MainSystem.NetworkState < ClientState.Connected || !__instance.packed) return true;
            return !MissingBases.Holds(__instance) && MissingBases.PutOnBase(__instance);
        }
    }

    /// <summary>
    /// Nobody can fly it from here
    /// </summary>
    [HarmonyPatch(typeof(SpaceTracking), "FlyVessel")]
    public class MissingBase_FlyVessel
    {
        [HarmonyPrefix]
        private static bool PrefixFlyVessel(SpaceTracking __instance) => MissingBase_SetActiveVessel.MayFly(__instance.SelectedVessel);
    }

    [HarmonyPatch(typeof(FlightGlobals), "setActiveVessel", new[] { typeof(Vessel), typeof(bool), typeof(bool) })]
    public class MissingBase_SetActiveVessel
    {
        [HarmonyPrefix]
        private static bool PrefixSetActiveVessel(Vessel v, bool force, ref bool __result)
        {
            if (force || MayFly(v)) return true;
            __result = false;
            return false;
        }

        internal static bool MayFly(Vessel vessel)
        {
            if (MainSystem.NetworkState >= ClientState.Connected && MissingBases.WasLeftBesideUs(vessel))
            {
                LunaScreenMsg.PostScreenMessage(LocalizationContainer.ScreenText.LeftInTheGround, 10f, ScreenMessageStyle.UPPER_CENTER);
                return false;
            }

            if (MainSystem.NetworkState < ClientState.Connected || !MissingBases.Holds(vessel)) return true;
            MissingBases.Tell(MissingBases.Under(vessel));
            return false;
        }
    }
}
