using Contracts;
using HarmonyLib;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// KSP takes back offered contracts and makes new ones whenever the reputation changes. It cannot make any in the editor, where the reputation
    /// only changes because of another player, so the offers were gone and nothing came instead. It does the same again in the next scene.
    /// </summary>
    [HarmonyPatch(typeof(ContractSystem), "OnReputationChanged")]
    public class ContractSystem_OnReputationChanged
    {
        [HarmonyPrefix]
        private static bool PrefixOnReputationChanged() => !HighLogic.LoadedSceneIsEditor;
    }
}
