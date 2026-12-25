using HarmonyLib;
using LmpClient.Systems.ShareFunds;
using LmpClient.Systems.ShareReputation;
using LmpClient.Systems.ShareScience;
using LmpCommon.Enums;
using System.Linq;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// KSP reads these from the saved game in every scene. When a flight begins it takes the price of the rocket right after that.
    /// </summary>
    [HarmonyPatch(typeof(Funding), nameof(Funding.OnLoad))]
    public class Funding_OnLoad
    {
        [HarmonyPostfix]
        private static void PostfixOnLoad(ref double ___funds) => ___funds = ShareFundsSystem.Singleton.Loaded(___funds);
    }

    [HarmonyPatch(typeof(ResearchAndDevelopment), nameof(ResearchAndDevelopment.OnLoad))]
    public class ResearchAndDevelopment_OnLoad
    {
        /// <summary>
        /// KSP adds the parts that every career begins with, also those of mods, only while nothing is researched. The server does not know them,
        /// so an agency would lose them with the first technology.
        /// </summary>
        [HarmonyPrefix]
        private static void PrefixOnLoad(ResearchAndDevelopment __instance, ConfigNode node)
        {
            if (MainSystem.NetworkState < ClientState.Connected) return;

            foreach (var known in node.GetNodes("Tech").Where(t => t.GetValue("id") == "start"))
                node.RemoveNode(known);
            var start = Traverse.Create(__instance).Method("getInitialTech").GetValue<ConfigNode>();
            start.AddValue("cost", 0);
            node.AddNode(start);
        }

        [HarmonyPostfix]
        private static void PostfixOnLoad(ref float ___science) => ___science = ShareScienceSystem.Singleton.Loaded(___science);
    }

    [HarmonyPatch(typeof(Reputation), nameof(Reputation.OnLoad))]
    public class Reputation_OnLoad
    {
        [HarmonyPostfix]
        private static void PostfixOnLoad(ref float ___rep) => ___rep = ShareReputationSystem.Singleton.Loaded(___rep);
    }
}
