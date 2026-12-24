using LmpClient.Base;

namespace LmpClient.Systems.ShareReputation
{
    public class ShareReputationEvents : SubSystem<ShareReputationSystem>
    {
        public void ReputationChanged(float reputation, TransactionReasons reason)
        {
            var change = (float)System.Shared.ChangedTo(reputation);
            if (System.IgnoreEvents || change == 0) return;

            LunaLog.Log($"Reputation changed to: {reputation} reason: {reason}");
            System.Shared.Sent(change);
            System.MessageSender.SendReputationMsg(reputation, change, reason.ToString());
        }
    }
}
