using LmpCommon.Message.Data.ShareProgress;
using LunaConfigNode.CfgNode;
using System.Globalization;
using System.Linq;

namespace Server.System.Scenario
{
    public partial class ScenarioDataUpdater
    {
        /// <summary>
        /// Puts the milestones that a player reported, with everything below them, into a ProgressTracking scenario.
        /// </summary>
        public static void WriteAchievement(ConfigNode scenario, ShareProgressAchievementsMsgData achievementMsg)
        {
            var progressNodeHeader = scenario.GetNode("Progress")?.Value;
            if (progressNodeHeader == null) return;

            var receivedNode = ParseClientConfigNode(achievementMsg.Data, achievementMsg.NumBytes, achievementMsg.Id);

            // Strip any duplicate crew item entries before persisting. Without this
            // the file grows unboundedly across sessions and triggers multi-second
            // hangs on every client scene transition (see issue #542).
            DedupeCrewLists(receivedNode);

            var specificNode = progressNodeHeader.GetNode(achievementMsg.Id)?.Value;
            if (specificNode == null)
            {
                progressNodeHeader.AddNode(receivedNode);
                return;
            }

            var merged = MergeAchievements(specificNode, receivedNode);
            if (!ReferenceEquals(merged, specificNode)) progressNodeHeader.ReplaceNode(specificNode, merged);
        }

        private const string Reached = "reached", Completed = "completed", CompletedManned = "completedManned", CompletedUnmanned = "completedUnmanned";

        /// <summary>
        /// Two members can report at the same time, and then each report lacks what the other one has just reached. Nothing that is known gets
        /// lost: a completed milestone stays completed, and the higher record counts.
        /// </summary>
        private static ConfigNode MergeAchievements(ConfigNode known, ConfigNode received)
        {
            var receivedIsFurther = Progress(received) > Progress(known);
            var merged = receivedIsFurther ? received : known;
            var other = receivedIsFurther ? known : received;

            foreach (var knownSub in known.GetAllNodes().Where(n => Progress(n) > 0).ToArray())
            {
                var receivedSub = received.GetNode(knownSub.Name)?.Value;
                var mergedSub = receivedSub == null ? knownSub : MergeAchievements(knownSub, receivedSub);
                var present = merged.GetNode(knownSub.Name)?.Value;
                if (present == null) merged.AddNode(mergedSub);
                else if (!ReferenceEquals(present, mergedSub)) merged.ReplaceNode(present, mergedSub);
            }

            if (!receivedIsFurther)
                foreach (var newSub in received.GetAllNodes().Where(n => Progress(n) > 0 && known.GetNode(n.Name) == null).ToArray())
                    merged.AddNode(newSub);

            if (Has(other, CompletedManned) && Has(merged, CompletedUnmanned) || Has(other, CompletedUnmanned) && Has(merged, CompletedManned) ||
                Has(other, Completed) && !Has(merged, Completed))
            {
                var state = Has(merged, CompletedManned) ? CompletedManned : CompletedUnmanned;
                merged.CreateValue(new CfgNodeValue<string, string>(Completed, merged.GetValue(state).Value));
                merged.RemoveValue(state);
            }

            if (Record(other) > Record(merged)) merged.UpdateValue("record", other.GetValue("record").Value);
            return merged;
        }

        private static bool Has(ConfigNode node, string value) => node.GetValue(value) != null;

        /// <summary>0 for a node that is no milestone, like the crew that reached one</summary>
        private static int Progress(ConfigNode node) =>
            Has(node, Completed) || Has(node, CompletedManned) || Has(node, CompletedUnmanned) ? 2 : Has(node, Reached) ? 1 : 0;

        private static double Record(ConfigNode node) =>
            double.TryParse(node.GetValue("record")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var record) ? record : double.MinValue;
    }
}
