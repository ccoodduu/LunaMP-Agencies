using System.Collections.Generic;
using HarmonyLib;
using LmpClient.Systems.ShareAchievements;

namespace LmpTestHarness
{
    /// <summary>
    /// The milestones of KSP's career: which ones this game knows, and for which ones it was paid.
    /// </summary>
    internal static class MilestoneCommands
    {
        private static readonly List<object[]> Payments = new List<object[]>();

        public static object Paid() => Payments;

        /// <summary>
        /// By path, for example Kerbin/Orbit: whether it is complete, with and without a crew, and from where the next step of a record is paid.
        /// </summary>
        public static object Known()
        {
            var known = new SortedDictionary<string, string>();
            Add(known, "", ProgressTracking.Instance.achievementTree);
            return known;
        }

        private static void Add(IDictionary<string, string> known, string path, ProgressTree tree)
        {
            for (var i = 0; i < tree.Count; i++)
            {
                var node = tree[i];
                if (!node.IsReached) continue;
                // KSP does not look for a crew when a record is set. After the next loading screen it says both.
                var more = !ShareAchievementsSystem.IsRecord(node) ? $"crew {node.IsCompleteManned}, no crew {node.IsCompleteUnmanned}"
                    : node.IsComplete ? "record" : $"record, next step at {Traverse.Create(node).Field("rewardThreshold").GetValue()}";
                known[path + node.Id] = $"{(node.IsComplete ? "complete" : "reached")}, {more}";
                Add(known, path + node.Id + "/", node.Subtree);
            }
        }

        [HarmonyPatch(typeof(ProgressNode), "AwardProgress")]
        private static class Payment
        {
            private static void Postfix(string description, float funds) => Payments.Add(new object[] { description, funds });
        }
    }
}
