using LmpClient.Base;

namespace LmpClient.Systems.ShareScience
{
    public class ShareScienceEvents : SubSystem<ShareScienceSystem>
    {
        public void ScienceChanged(float science, TransactionReasons reason)
        {
            var change = (float)System.Shared.ChangedTo(science);
            if (LmpClient.Systems.Agency.ToolingClient.BalanceAuthorityEnabled) return;
            if (System.IgnoreEvents || change == 0) return;

            System.Shared.Sent(change);
            System.MessageSender.SendScienceMessage(science, change, reason.ToString());
        }
    }
}
