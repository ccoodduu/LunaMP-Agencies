using LmpClient.Systems.ShareProgress;
using LmpCommon.Enums;

namespace LmpClient.Systems.ShareFunds
{
    public class ShareFundsSystem : ShareProgressBaseSystem<ShareFundsSystem, ShareFundsMessageSender, ShareFundsMessageHandler>
    {
        public override string SystemName { get; } = nameof(ShareFundsSystem);

        private ShareFundsEvents ShareFundsEvents { get; } = new ShareFundsEvents();

        private double _lastFunds;

        public SharedCurrency Shared { get; } = new SharedCurrency();

        //This queue system is not used because we use one big queue in ShareCareerSystem for this system.
        protected override bool ShareSystemReady => true;

        protected override GameMode RelevantGameModes => GameMode.Career;

        protected override void OnEnabled()
        {
            base.OnEnabled();
            Shared.Reset();

            if (!CurrentGameModeIsRelevant) return;
            GameEvents.OnFundsChanged.Add(ShareFundsEvents.FundsChanged);
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();

            //Always try to remove the event, as when we disconnect from a server the server settings will get the default values
            GameEvents.OnFundsChanged.Remove(ShareFundsEvents.FundsChanged);

            _lastFunds = 0;
        }

        public override void SaveState()
        {
            base.SaveState();
            _lastFunds = Funding.Instance.Funds;
        }

        public override void RestoreState()
        {
            base.RestoreState();
            Funding.Instance.SetFunds(_lastFunds, TransactionReasons.None);
        }

        public double Loaded(double saved) => Shared.Loaded(saved, Enabled && CurrentGameModeIsRelevant && !LmpClient.Systems.Agency.ToolingClient.BalanceAuthorityEnabled,
            LowestAmount);

        public void SetFundsWithoutTriggeringEvent(double funds)
        {
            if (!CurrentGameModeIsRelevant)
            {
                LmpClient.Diagnostics.PlaytestDiagnostics.Write("client.funds.skip", () => $"reason=game-mode requested={funds}");
                return;
            }
            LmpClient.Diagnostics.PlaytestDiagnostics.Write("client.funds.apply-before", () => $"current={Funding.Instance.Funds} requested={funds}");

            StartIgnoringEvents();
            Funding.Instance.SetFunds(funds, TransactionReasons.None);
            StopIgnoringEvents();
            LmpClient.Diagnostics.PlaytestDiagnostics.Write("client.funds.applied", () => $"actual={Funding.Instance.Funds}");
            LmpClient.Diagnostics.PlaytestDiagnostics.RequestSnapshot();
        }
    }
}
