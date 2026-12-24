using LmpClient.Base;

namespace LmpClient.Systems.ShareFunds
{
    public class ShareFundsEvents : SubSystem<ShareFundsSystem>
    {
        public void FundsChanged(double funds, TransactionReasons reason)
        {
            var change = System.Shared.ChangedTo(funds);
            if (LmpClient.Systems.Agency.ToolingClient.Enabled) return;
            LunaLog.Log($"Funds changed to: {funds} reason: {reason}");

            if (System.IgnoreEvents || LmpClient.Systems.Agency.ToolingClient.BalanceAuthorityEnabled || change == 0) return;
            System.Shared.Sent(change);
            System.MessageSender.SendFundsMessage(funds, change, reason.ToString());
        }
    }
}
