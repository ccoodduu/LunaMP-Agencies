using HarmonyLib;
using UnityEngine;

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

            LandBesideSomethingSteep(__instance);
        }

        /// <summary>
        /// A kerbal that lands and has just touched something steep falls on, so that it slides off a wall. One that stays there, on the ground and
        /// against the wall, began to fall again and again and could not walk any more. After a second it has landed.
        /// </summary>
        private static void LandBesideSomethingSteep(KerbalEVA eva)
        {
            var landing = eva.On_land_start;
            var land = landing.OnEvent;
            float first = 0, last = float.MinValue;
            landing.OnEvent = () =>
            {
                land();
                if (landing.GoToStateOnEvent != eva.st_idle_fl || eva.vessel.srfSpeed > 1) return;

                if (Time.fixedTime - last > 0.5f) first = Time.fixedTime;
                last = Time.fixedTime;
                if (last - first > 1)
                    landing.GoToStateOnEvent = Vector3.Dot(eva.transform.up, eva.vessel.upAxis) > 0.8f ? eva.st_land : eva.st_recover;
            };
        }
    }
}
