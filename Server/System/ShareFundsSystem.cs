using LmpCommon.Message.Data.ShareProgress;
using Server.Agency;
using Server.Client;
using Server.Log;

namespace Server.System
{
    public static class ShareFundsSystem
    {
        public static void FundsReceived(ClientStructure client, ShareProgressFundsMsgData data)
        {
            if (AgencyEconomyStore.Enabled) { AgencyEconomyStore.SendTo(client); return; }
            var isLaunch = data.Reason == "VesselRollout";
            if (isLaunch) LaunchesUnderWay.PieceComes(client.PlayerName);
            var agency = AgencySystem.GetAgency(client.AgencyId);
            if (agency == null)
            {
                LunaLog.Warning($"[Agency] Dropping funds update from {client.PlayerName}: no agency assigned.");
                return;
            }

            // Leaderboard: only positive deltas count toward lifetime earned.
            // Spending money on parts / contracts shouldn't reduce the
            // historical total, but receiving rewards / transfers / recoveries
            // should accumulate.
            if (data.Change > 0)
            {
                lock (agency.Lock) agency.LifetimeFundsEarned += data.Change;
            }

            // The sender hears the total too: another member may have changed it at the same time.
            AgencyCareer.ChangeFunds(agency, before =>
            {
                client.FundsChanges++;
                var total = AgencyCareer.PossibleFunds(before + data.Change);
                LunaLog.Info($"[Agency] FundsUpdate agency='{agency.Name}' player={client.PlayerName} before={before} after={total} reason={data.Reason}");
                return total;
            }, data.Reason ?? "funds-update");
            if (isLaunch) LaunchesUnderWay.PriceIsPaid(client.PlayerName);
        }
    }
}
