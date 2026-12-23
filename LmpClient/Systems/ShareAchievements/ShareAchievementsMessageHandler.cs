using HarmonyLib;
using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Extensions;
using LmpClient.Systems.ShareFunds;
using LmpClient.Systems.ShareReputation;
using LmpClient.Systems.ShareScience;
using LmpCommon.Message.Data.ShareProgress;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Types;
using System;
using System.Collections.Concurrent;
using System.Globalization;

namespace LmpClient.Systems.ShareAchievements
{
    public class ShareAchievementsMessageHandler : SubSystem<ShareAchievementsSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (!(msg.Data is ShareProgressBaseMsgData msgData)) return;
            if (msgData.ShareProgressMessageType != ShareProgressMessageType.AchievementsUpdate) return;

            if (msgData is ShareProgressAchievementsMsgData data)
            {
                var node = Deserialize(data.Data, data.NumBytes);
                var id = data.Id;

                LunaLog.Log("Queue AchievementsUpdate");
                System.QueueAction(() =>
                {
                    AchievementUpdate(id, node);
                });
            }
        }


        private static void AchievementUpdate(string id, ConfigNode node)
        {
            var incomingAchievement = node == null ? null : ConvertToAchievement(id, node);
            if (incomingAchievement == null) return;

            System.StartIgnoringEvents();
            ShareFundsSystem.Singleton.StartIgnoringEvents();
            ShareScienceSystem.Singleton.StartIgnoringEvents();
            ShareReputationSystem.Singleton.StartIgnoringEvents();

            var achievementIndex = -1;
            for (var i = 0; i < ProgressTracking.Instance.achievementTree.Count; i++)
            {
                if (ProgressTracking.Instance.achievementTree[i].Id != incomingAchievement.Id) continue;
                achievementIndex = i;
                break;
            }

            if (achievementIndex != -1)
            {
                //found the same achievement in the achievementTree
                ReachWithSubAchievements(ProgressTracking.Instance.achievementTree[achievementIndex], incomingAchievement, node);

                LunaLog.Log($"Achievement was updated: {incomingAchievement.Id}");
            }
            else
            {
                //didn't found the same achievement in the achievmentTree
                ProgressTracking.Instance.achievementTree.AddNode(incomingAchievement);
                LunaLog.Log($"Achievement was added: {incomingAchievement.Id}");
            }


            //Listen to the events again.
            //Restore funds, science and reputation in case the achievement action changed some of that.
            ShareFundsSystem.Singleton.StopIgnoringEvents(true);
            ShareScienceSystem.Singleton.StopIgnoringEvents(true);
            ShareReputationSystem.Singleton.StopIgnoringEvents(true);
            System.StopIgnoringEvents();
        }

        /// <summary>
        /// A planet has its achievements, like the first orbit, below it. KSP pays for those and picks contracts by them.
        /// </summary>
        private static void ReachWithSubAchievements(ProgressNode known, ProgressNode incoming, ConfigNode node)
        {
            foreach (var sub in known.Subtree)
            {
                var subNode = node.GetNode(sub.Id);
                var incomingSub = subNode == null ? null : ConvertToAchievement(sub.Id, subNode);
                if (incomingSub != null) ReachWithSubAchievements(sub, incomingSub, subNode);
            }

            if (!known.IsReached && incoming.IsReached) known.Reach();
            if (!known.IsComplete && incoming.IsComplete) known.Complete();

            // The rest: whether a crew was there, by which KSP picks contracts, and the value of a record. Only a record can get worse by
            // loading. A planet would load its sub-achievements without the events.
            var isHigher = ShareAchievementsSystem.IsRecord(known) && RecordOf(node) > Traverse.Create(known).Field<double>("record").Value;
            if (isHigher || incoming.IsComplete && known.Subtree.Count == 0) known.Load(node);
        }

        private static double RecordOf(ConfigNode node) =>
            double.TryParse(node.GetValue("record"), NumberStyles.Float, CultureInfo.InvariantCulture, out var record) ? record : 0;

        private static ConfigNode Deserialize(byte[] data, int numBytes)
        {
            ConfigNode node = null;
            try
            {
                node = data.DeserializeToConfigNode(numBytes);
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Error while deserializing achievement configNode: {e}");
            }

            if (node == null) LunaLog.LogError("[LMP]: Error, the achievement configNode was null.");
            return node;
        }

        private static ProgressNode ConvertToAchievement(string id, ConfigNode node)
        {
            try
            {
                var achievement = new ProgressNode(id, false);
                achievement.Load(node);
                return achievement;
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Error while loading achievement {id}: {e}");
                return null;
            }
        }
    }
}
