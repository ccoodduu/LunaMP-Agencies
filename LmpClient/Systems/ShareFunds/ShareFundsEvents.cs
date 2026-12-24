using LmpClient.Base;

namespace LmpClient.Systems.ShareFunds
{
    public class ShareFundsEvents : SubSystem<ShareFundsSystem>
    {
        public void FundsChanged(double funds, TransactionReasons reason)
        {
            if (LmpClient.Systems.Agency.ToolingClient.Enabled) return;
            LunaLog.Log($"Funds changed to: {funds} reason: {reason}");

            if (System.IgnoreEvents || LmpClient.Systems.Agency.ToolingClient.BalanceAuthorityEnabled) return;
            System.MessageSender.SendFundsMessage(funds, reason.ToString());
        }
    }
}
