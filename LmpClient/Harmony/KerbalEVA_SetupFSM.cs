using HarmonyLib;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// KSP lets a kerbal board from the middle of a ladder, but not where it ends. The ladder of ReStock's Mk2 lander can ends right at the hatch, so
    /// after going out the key to board often did nothing until the kerbal climbed down a bit.
    /// </summary>
    [HarmonyPatch(typeof(KerbalEVA))]
    [HarmonyPatch("SetupFSM")]
    public class KerbalEVA_SetupFSM
    {
        [HarmonyPostfix]
        private static void PostfixSetupFSM(KerbalEVA __instance)
        {
            var boarding = __instance.On_boardPart;
            var isPossible = boarding.OnCheckCondition;
            var end = __instance.st_ladder_end_reached;
            var middle = __instance.st_ladder_idle;
            boarding.OnCheckCondition = state => isPossible(state == end ? middle : state);
            __instance.fsm.AddEvent(boarding, end);
        }
    }
}
