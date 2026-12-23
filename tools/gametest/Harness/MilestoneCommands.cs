using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using LmpClient;
using LmpClient.Systems.ShareAchievements;
using UnityEngine;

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

        /// <summary>
        /// Tells the other members ten times a second about one milestone, for the given seconds.
        /// </summary>
        public static object Report(string[] args)
        {
            MainSystem.Singleton.StartCoroutine(Report(args[0], int.Parse(args[1]) * 10));
            return null;
        }

        private static IEnumerator Report(string id, int times)
        {
            for (var i = 0; i < times; i++)
            {
                if (ProgressTracking.Instance) ShareAchievementsSystem.Singleton.MessageSender.SendAchievementsMessage(ProgressTracking.Instance.FindNode(id));
                yield return new WaitForSecondsRealtime(0.1f);
            }
        }

        [HarmonyPatch(typeof(ProgressNode), "AwardProgress")]
        private static class Payment
        {
            private static void Postfix(string description, float funds) => Payments.Add(new object[] { description, funds });
        }
    }
}
