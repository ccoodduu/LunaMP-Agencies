using LmpCommon.Message.Data.ShareProgress;
using LunaConfigNode.CfgNode;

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

            var specificNode = progressNodeHeader.GetNode(achievementMsg.Id);
            if (specificNode != null) progressNodeHeader.ReplaceNode(specificNode.Value, receivedNode);
            else progressNodeHeader.AddNode(receivedNode);
        }
    }
}
