using LmpCommon.Message.Data.ShareProgress;
using LunaConfigNode.CfgNode;
using System.Linq;

namespace Server.System.Scenario
{
    public partial class ScenarioDataUpdater
    {
        /// <summary>
        /// Puts a strategy that a player changed into a StrategySystem scenario
        /// </summary>
        public static void WriteStrategy(ConfigNode scenario, StrategyInfo strategy)
        {
            var strategies = scenario.GetNode("STRATEGIES")?.Value;
            var received = ParseClientConfigNode(strategy.Data, strategy.NumBytes, "STRATEGY");
            if (strategies == null || received.IsEmpty()) return;

            var known = strategies.GetNodes("STRATEGY").Select(v => v.Value).FirstOrDefault(n => n.GetValue("name")?.Value == strategy.Name);
            if (known != null) strategies.ReplaceNode(known, received);
            else strategies.AddNode(received);
        }
    }
}
