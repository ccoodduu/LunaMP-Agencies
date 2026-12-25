using HarmonyLib;
using LmpClient.Systems.KscWalk;
using LmpCommon.Enums;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// The green button in the window of an experiment
    /// </summary>
    [HarmonyPatch(typeof(ModuleScienceExperiment), "keepData")]
    public class ModuleScienceExperiment_KeepData
    {
        [HarmonyPostfix]
        private static void PostfixKeepData(ModuleScienceExperiment __instance, ScienceData pageData)
        {
            if (MainSystem.NetworkState < ClientState.Connected) return;

            KscReports.Kept(__instance, pageData);
        }
    }
}
