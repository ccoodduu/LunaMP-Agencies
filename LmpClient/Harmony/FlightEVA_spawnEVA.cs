using HarmonyLib;
using LmpClient.Systems.Aboard;
using UnityEngine;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// The pilot cannot send the kerbal of another player outside.
    /// </summary>
    [HarmonyPatch(typeof(FlightEVA), nameof(FlightEVA.spawnEVA), typeof(ProtoCrewMember), typeof(Part), typeof(Transform), typeof(bool))]
    public class FlightEVA_spawnEVA
    {
        [HarmonyPrefix]
        private static bool PrefixSpawnEVA(ProtoCrewMember pCrew, ref KerbalEVA __result)
        {
            if (pCrew == null || AboardSystem.IsFree(pCrew.name)) return true;

            LunaScreenMsg.PostScreenMessage($"{pCrew.name} is another player.", 3f, ScreenMessageStyle.UPPER_CENTER);
            __result = null;
            return false;
        }
    }
}
