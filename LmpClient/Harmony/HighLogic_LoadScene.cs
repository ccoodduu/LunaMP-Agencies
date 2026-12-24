using HarmonyLib;
using LmpClient.Systems.KscWalk;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// Who came to the VAB, the SPH or the tracking station on foot goes back to the kerbal at the door and not to the overview.
    /// </summary>
    [HarmonyPatch(typeof(HighLogic))]
    [HarmonyPatch("LoadScene")]
    public class HighLogic_LoadScene
    {
        [HarmonyPrefix]
        private static bool PrefixLoadScene(GameScenes scene) => scene != GameScenes.SPACECENTER || !KscBuildingSystem.Singleton.TryReturnToKerbal();
    }
}
