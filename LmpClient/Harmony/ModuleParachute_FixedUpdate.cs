using HarmonyLib;
using LmpClient.Extensions;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// Opens the parachute of another player's vessel when its owner's has opened. KSP waits until it is safe to open, but the
    /// air around that vessel is not calculated here, so it would wait forever.
    /// </summary>
    [HarmonyPatch(typeof(ModuleParachute))]
    [HarmonyPatch("FixedUpdate")]
    public class ModuleParachute_FixedUpdate
    {
        [HarmonyPrefix]
        private static void PrefixFixedUpdate(ModuleParachute __instance, out int __state)
        {
            __state = __instance.automateSafeDeploy;
            if (__instance.deploymentState == ModuleParachute.deploymentStates.ACTIVE && OwnerHasOpened(__instance))
                __instance.automateSafeDeploy = (int)ModuleParachute.deploymentSafeStates.NONE;
        }

        [HarmonyPostfix]
        private static void PostfixFixedUpdate(ModuleParachute __instance, int __state) => __instance.automateSafeDeploy = __state;

        private static bool OwnerHasOpened(ModuleParachute parachute)
        {
            if (!parachute.vessel || !parachute.vessel.IsImmortal()) return false;

            var owners = parachute.snapshot?.moduleValues.GetValue(nameof(ModuleParachute.persistentState));
            return owners == nameof(ModuleParachute.deploymentStates.SEMIDEPLOYED) || owners == nameof(ModuleParachute.deploymentStates.DEPLOYED);
        }
    }

    /// <summary>
    /// KSP cuts a parachute that is out of the air. Only the owner knows, and LMP sends it.
    /// </summary>
    [HarmonyPatch(typeof(ModuleParachute))]
    [HarmonyPatch("UpdateCut")]
    public class ModuleParachute_UpdateCut
    {
        [HarmonyPrefix]
        private static bool PrefixUpdateCut(ModuleParachute __instance) => !__instance.vessel || !__instance.vessel.IsImmortal();
    }
}
