using LmpCommon.Message.Data.ShareProgress;
using Server.Agency;
using Server.Client;
using Server.Log;
using Server.Settings.Structures;
using System;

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

            client.FundsChanges++;
            var total = agency.Funds + data.Change;
            if (!GameplaySettings.SettingsStore.AllowNegativeCurrency) total = Math.Max(0, total);
            LunaLog.Info($"[Agency] FundsUpdate agency='{agency.Name}' player={client.PlayerName} before={agency.Funds} after={total} reason={data.Reason}");

            // Leaderboard: only positive deltas count toward lifetime earned.
            // Spending money on parts / contracts shouldn't reduce the
            // historical total, but receiving rewards / transfers / recoveries
            // should accumulate.
            if (data.Change > 0)
            {
                lock (agency.Lock) agency.LifetimeFundsEarned += data.Change;
            }

            // Persist to this agency's Funding scenario, not the global one.
            AgencyScenarioUpdater.WriteFunds(agency.Id, total);

            // Reflect the headline value on the Agency entity so admin UI
            // and join-time sync stay accurate without re-reading scenarios.
            AgencySystem.SetAgencyFunds(agency, total, data.Reason ?? "funds-update");

            // The sender hears it too: another member may have changed the total at the same time.
            AgencyFanout.PushFundsToMembers(agency, total, data.Reason);
            if (isLaunch) LaunchesUnderWay.PriceIsPaid(client.PlayerName);
        }
    }
}
