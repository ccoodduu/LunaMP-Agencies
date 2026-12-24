using LmpCommon.Message.Data.ShareProgress;
using Server.Agency;
using Server.Client;
using Server.Log;
using Server.Settings.Structures;
using System;

namespace Server.System
{
    public static class ShareScienceSystem
    {
        public static void ScienceReceived(ClientStructure client, ShareProgressScienceMsgData data)
        {
            if (AgencyEconomyStore.Enabled) { AgencyEconomyStore.SendTo(client); return; }
            var agency = AgencySystem.GetAgency(client.AgencyId);
            if (agency == null)
            {
                LunaLog.Warning($"[Agency] Dropping science update from {client.PlayerName}: no agency assigned.");
                return;
            }

            client.ScienceChanges++;
            var total = agency.Science + data.Change;
            if (!GameplaySettings.SettingsStore.AllowNegativeCurrency) total = Math.Max(0, total);
            LunaLog.Info($"[Agency] ScienceUpdate agency='{agency.Name}' player={client.PlayerName} before={agency.Science} after={total} reason={data.Reason}");

            // Leaderboard: only positive deltas count toward lifetime
            // generated. Spending science on tech nodes shouldn't reduce
            // the cumulative produced figure.
            if (data.Change > 0)
            {
                lock (agency.Lock) agency.LifetimeScienceGenerated += data.Change;
            }

            AgencyScenarioUpdater.WriteScience(agency.Id, total);
            AgencySystem.SetAgencyScience(agency, total, data.Reason ?? "science-update");

            AgencyFanout.PushScienceToMembers(agency, total, data.Reason);
        }
    }
}
