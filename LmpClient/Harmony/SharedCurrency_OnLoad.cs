using HarmonyLib;
using LmpClient.Systems.ShareFunds;
using LmpClient.Systems.ShareReputation;
using LmpClient.Systems.ShareScience;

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
