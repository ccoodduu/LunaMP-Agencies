using Expansions;
using HarmonyLib;
using KSP.UI.Screens;
using LmpClient.Localization;
using LmpClient.Systems.Mod;
using LmpCommon.Dlc;

namespace LmpClient.Harmony
{
    /// <summary>
    /// A kerbal in the suit of a DLC is another part on EVA, which a player without the DLC does not have. KSP then uses the normal suit.
    /// </summary>
    [HarmonyPatch(typeof(ExpansionsLoader), nameof(ExpansionsLoader.IsExpansionKerbalSuitInstalled))]
    public class ExpansionsLoader_ServerSuits
    {
        [HarmonyPostfix]
        private static void Postfix(ProtoCrewMember.KerbalSuit suit, ref bool __result)
        {
            var dlc = suit == ProtoCrewMember.KerbalSuit.Vintage ? KspDlc.MakingHistory
                : suit == ProtoCrewMember.KerbalSuit.Future ? KspDlc.BreakingGround : KspDlc.None;
            if ((dlc & ServerDlcs.Excluded) != 0) __result = false;
        }
    }

    /// <summary>
    /// Only Making History has launch sites
    /// </summary>
    [HarmonyPatch(typeof(EditorDriver), nameof(EditorDriver.OtherLaunchSitesValid))]
    public class EditorDriver_ServerLaunchSites
    {
        [HarmonyPostfix]
        private static void Postfix(ref bool __result)
        {
            if ((KspDlc.MakingHistory & ServerDlcs.Excluded) != 0) __result = false;
        }
    }

    [HarmonyPatch(typeof(EditorPartList), "Awake")]
    public class EditorPartList_ServerParts
    {
        [HarmonyPostfix]
        private static void Postfix(EditorPartList __instance)
        {
            if (__instance.ExcludeFilters == null) return;

            __instance.ExcludeFilters.AddFilter(new EditorPartListFilter<AvailablePart>("LmpServerDlcs", part => !ServerDlcs.IsExcluded(part)));
            var hidden = ServerDlcs.Installed & ServerDlcs.Excluded;
            if (hidden != KspDlc.None)
                LunaScreenMsg.PostScreenMessage(string.Format(LocalizationContainer.ModWindowText.DlcIsHidden, DlcRules.Titles(hidden, LocalizationContainer.ModWindowText.And)), 10f, ScreenMessageStyle.UPPER_CENTER);
        }
    }
}
