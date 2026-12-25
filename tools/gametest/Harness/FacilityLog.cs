using HarmonyLib;
using UnityEngine;
using Upgradeables;

namespace LmpTestHarness
{
    [HarmonyPatch(typeof(UpgradeableObject), "setLevel")]
    internal static class FacilityLog
    {
        private static void Prefix(UpgradeableObject __instance, out int __state) => __state = __instance.FacilityLevel;

        private static void Postfix(UpgradeableObject __instance, int lvl, int __state)
        {
            if (__instance.id != null && (__instance.id.Contains("LaunchPad") || __instance.id.Contains("Runway")))
                Debug.Log($"[Harness]: {__instance.id} gets level {lvl} of {__instance.MaxLevel}, had {__state}, frame {Time.frameCount}");
        }
    }
}
