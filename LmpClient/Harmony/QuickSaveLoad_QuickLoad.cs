using HarmonyLib;
using LmpClient.Base;
using LmpClient.Localization;
using LmpCommon.Enums;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// This harmony patch is intended to deny the loading while in a multiplayer game
    /// </summary>
    [HarmonyPatch(typeof(QuickSaveLoad))]
    [HarmonyPatch("quickLoad")]
    public class QuickSaveLoad_QuickLoad
    {
        [HarmonyPrefix]
        private static bool PrefixQuickLoad()
        {
            if (MainSystem.NetworkState < ClientState.Connected) return true;

            LunaScreenMsg.PostScreenMessage(string.Format(LocalizationContainer.ScreenText.CannotLoadGames, KeyNames.Of(GameSettings.QUICKSAVE), KeyNames.Of(GameSettings.QUICKLOAD)), 8f, ScreenMessageStyle.UPPER_CENTER);

            return false;
        }
    }
}
