using HarmonyLib;
using LmpClient.Localization;
using LmpClient.Systems.Status;
using LmpCommon.Enums;
using LmpCommon.Ksc;
using System.Linq;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// KSP does not change a building where a craft stands. It does not know of the rocket of a player whose launch is loading, and a new launch pad
    /// would come up through that rocket.
    /// </summary>
    [HarmonyPatch(typeof(SpaceCenterBuilding))]
    [HarmonyPatch("WarnOfObstructingVessels")]
    public class SpaceCenterBuilding_WarnOfObstructingVessels
    {
        [HarmonyPostfix]
        private static void PostfixWarnOfObstructingVessels(SpaceCenterBuilding __instance, bool includeGrounds, ref bool __result)
        {
            if (__result || !includeGrounds || MainSystem.NetworkState < ClientState.Connected || !__instance.Facility) return;

            var id = __instance.Facility.id;
            var site = id == "SpaceCenter/LaunchPad" ? KscBuilding.LaunchPad : id == "SpaceCenter/Runway" ? KscBuilding.Runway : KscBuilding.None;
            var launching = site == KscBuilding.None ? null : StatusSystem.Singleton.PlayerStatusList.Values.FirstOrDefault(p => p.Building == site);
            if (launching == null) return;

            var text = LocalizationContainer.BuildingsText;
            LunaScreenMsg.PostScreenMessage(string.Format(text.LaunchHere, text.NameOf(site), launching.PlayerName), 5f, ScreenMessageStyle.UPPER_CENTER);
            __result = true;
        }
    }
}
