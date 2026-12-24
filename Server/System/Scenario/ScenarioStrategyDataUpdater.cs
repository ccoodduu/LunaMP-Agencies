using LmpCommon.Message.Data.ShareProgress;
using LunaConfigNode.CfgNode;
using System.Linq;

namespace Server.System.Scenario
{
    public partial class ScenarioDataUpdater
    {
        /// <summary>
        /// Puts a strategy that a player changed into a StrategySystem scenario, or takes it out. KSP takes every one in it for active
        /// </summary>
        public static void WriteStrategy(ConfigNode scenario, StrategyInfo strategy)
        {
            var strategies = scenario.GetNode("STRATEGIES")?.Value;
            var received = ParseClientConfigNode(strategy.Data, strategy.NumBytes, "STRATEGY");
            if (strategies == null || received.IsEmpty()) return;

            var active = strategies.GetNodes("STRATEGY").Select(v => v.Value).Where(n => n.GetValue("name")?.Value != strategy.Name).ToList();
            if (received.GetValue("isActive")?.Value != "False") active.Add(received);

            strategies.RemoveNode("STRATEGY"); // all of them
            foreach (var node in active) strategies.AddNode(node);
        }
    }
}
