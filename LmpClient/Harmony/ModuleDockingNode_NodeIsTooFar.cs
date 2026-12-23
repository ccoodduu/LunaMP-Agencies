using HarmonyLib;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// This harmony patch is intended to keep a port docked while its part is joined to the one of the other port. KSP opens it as soon as
    /// they are a meter apart in one physics step, which can happen when we move the vessel of another player
    /// </summary>
    [HarmonyPatch(typeof(ModuleDockingNode))]
    [HarmonyPatch("NodeIsTooFar")]
    public class ModuleDockingNode_NodeIsTooFar
    {
        [HarmonyPostfix]
        private static void PostfixNodeIsTooFar(ModuleDockingNode __instance, ref bool __result)
        {
            var other = __instance.otherNode;
            if (__result && other && __instance.fsm.CurrentState == __instance.st_docked_dockee &&
                (__instance.part.parent == other.part || other.part.parent == __instance.part))
                __result = false;
        }
    }
}
