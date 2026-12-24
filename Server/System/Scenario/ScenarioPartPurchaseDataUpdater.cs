using LmpCommon.Message.Data.ShareProgress;
using LunaConfigNode.CfgNode;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Server.System.Scenario
{
    public partial class ScenarioDataUpdater
    {
        private const string ExperimentalParts = "ExpParts";

        /// <summary>
        /// Puts the number of an experimental part, that a contract lends, into a ResearchAndDevelopment scenario
        /// </summary>
        public static void WriteExperimentalPart(ConfigNode scenario, ShareProgressExperimentalPartMsgData experimentalPartMsg)
        {
            var known = scenario.GetNode(ExperimentalParts)?.Value?.GetAllValues().Where(v => v.Key != experimentalPartMsg.PartName).ToList()
                        ?? new List<CfgNodeValue<string, string>>();
            if (experimentalPartMsg.Count > 0)
                known.Add(new CfgNodeValue<string, string>(experimentalPartMsg.PartName, experimentalPartMsg.Count.ToString(CultureInfo.InvariantCulture)));

            WriteExperimentalParts(scenario, known);
        }

        /// <summary>
        /// Older servers wrote a part named dummyPart when there was none, and a count of zero. KSP cannot read the first and takes the second for
        /// a part that may be used
        /// </summary>
        public static void MigrateExperimentalParts(ConfigNode scenario)
        {
            var parts = scenario.GetNode(ExperimentalParts)?.Value?.GetAllValues();
            if (parts != null && parts.Any(IsNoPart)) WriteExperimentalParts(scenario, parts.Where(v => !IsNoPart(v)).ToList());
        }

        private static bool IsNoPart(CfgNodeValue<string, string> part) => part.Key == "dummyPart" || part.Value == "0";

        /// <summary>KSP has no node when there is no such part</summary>
        private static void WriteExperimentalParts(ConfigNode scenario, List<CfgNodeValue<string, string>> parts)
        {
            scenario.RemoveNode(ExperimentalParts);
            if (parts.Count == 0) return;

            var node = new ConfigNode(ExperimentalParts, scenario);
            foreach (var part in parts) node.CreateValue(new CfgNodeValue<string, string>(part.Key, part.Value));
            scenario.AddNode(node);
        }
    }
}
