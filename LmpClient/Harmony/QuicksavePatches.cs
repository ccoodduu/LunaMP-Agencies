using HarmonyLib;
using LmpCommon.Enums;

namespace LmpClient.Harmony
{
    /// <summary>
    /// KSP's own quicksave only knows this game. Its keys belong to <see cref="Systems.Quicksave.QuicksaveSystem"/> in multiplayer.
    /// </summary>
    [HarmonyPatch(typeof(QuickSaveLoad), "Update")]
    public class QuickSaveLoad_Update
    {
        [HarmonyPrefix]
        private static bool Prefix() => MainSystem.NetworkState < ClientState.Connected;
    }
}
