using HarmonyLib;
using KSP.UI.Screens;
using LmpClient.Systems.Warp;

namespace LmpClient.Harmony
{
    /// <summary>
    /// All keys, buttons and mods end in this method. With a shared clock they only ask.
    /// </summary>
    [HarmonyPatch(typeof(TimeWarp), "setRate")]
    public class TimeWarp_SharedSetRate
    {
        [HarmonyPrefix]
        private static bool Prefix(int rateIdx, bool instantIfLower, ref bool __result)
        {
            // KSP sets instantIfLower when it lowers the rate itself because of the vessel.
            if (!SharedWarp.Enabled || WarpSystem.Singleton.SharedWarp.Applying || instantIfLower) return true;
            return __result = WarpSystem.Singleton.SharedWarp.RateRequested(rateIdx);
        }
    }

    [HarmonyPatch(typeof(TimeWarp), nameof(TimeWarp.WarpTo), typeof(double), typeof(double), typeof(double))]
    public class TimeWarp_SharedWarpTo
    {
        [HarmonyPrefix]
        private static bool Prefix(double UT)
        {
            if (!SharedWarp.Enabled) return true;
            WarpSystem.Singleton.SharedWarp.WarpTo(UT);
            return false;
        }
    }

    [HarmonyPatch(typeof(Planetarium), "FixedUpdate")]
    public class Planetarium_SharedClock
    {
        [HarmonyPrefix]
        private static void Prefix()
        {
            if (SharedWarp.Enabled) WarpSystem.Singleton.SharedWarp.Follow();
        }
    }

    /// <summary>
    /// KSP stops the warp when a player opens a building. That must not stop it for the others.
    /// </summary>
    [HarmonyPatch(typeof(UISpaceCenter), "Pause")]
    public class UISpaceCenter_SharedPause
    {
        [HarmonyPrefix]
        private static bool Prefix() => !SharedWarp.Enabled;
    }
}
