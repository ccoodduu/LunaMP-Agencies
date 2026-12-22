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

            var owners = OwnersParachute.State(parachute);
            return owners == nameof(ModuleParachute.deploymentStates.SEMIDEPLOYED) || owners == nameof(ModuleParachute.deploymentStates.DEPLOYED);
        }
    }

    /// <summary>
    /// KSP cuts a parachute that is out of the air or on the ground. Another player's vessel may seem to be there, so only its
    /// owner decides, and LMP sends it.
    /// </summary>
    [HarmonyPatch(typeof(ModuleParachute))]
    [HarmonyPatch("CutParachute")]
    public class ModuleParachute_CutParachute
    {
        [HarmonyPrefix]
        private static bool PrefixCutParachute(ModuleParachute __instance) => !__instance.vessel || !__instance.vessel.IsImmortal()
            || OwnersParachute.State(__instance) == nameof(ModuleParachute.deploymentStates.CUT);
    }

    internal static class OwnersParachute
    {
        /// <summary>LMP keeps what the owner sent in the saved state of the part.</summary>
        internal static string State(ModuleParachute parachute) =>
            parachute.snapshot?.moduleValues.GetValue(nameof(ModuleParachute.persistentState));
    }
}
