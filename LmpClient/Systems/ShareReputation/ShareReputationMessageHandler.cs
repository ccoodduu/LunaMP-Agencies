using System.Collections.Concurrent;
using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Systems.ShareCareer;
using LmpCommon.Message.Data.ShareProgress;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Types;

namespace LmpClient.Systems.ShareReputation
{
    public class ShareReputationMessageHandler : SubSystem<ShareReputationSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (!(msg.Data is ShareProgressBaseMsgData msgData)) return;
            if (msgData.ShareProgressMessageType != ShareProgressMessageType.ReputationUpdate) return;

            if (msgData is ShareProgressReputationMsgData data)
            {
                var reputation = data.Reputation; //create a copy of the reputation value so it will not change in the future.
                var counted = data.Counted;
                LunaLog.Log($"Queue ReputationUpdate with: {reputation}");
                ShareCareerSystem.Singleton.QueueAction(() =>
                {
                    ReputationUpdate(reputation, counted);
                });
            }
        }

        private static void ReputationUpdate(float reputation, int counted)
        {
            System.SetReputationWithoutTriggeringEvent((float)System.Shared.Answered(reputation, counted));
            LunaLog.Log($"ReputationUpdate received - reputation changed to: {reputation}");
        }
    }
}
