using LmpCommon.Message.Data.ShareProgress;
using Server.Agency;
using Server.Client;
using Server.Log;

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

            // Leaderboard: only positive deltas count toward lifetime
            // generated. Spending science on tech nodes shouldn't reduce
            // the cumulative produced figure.
            if (data.Change > 0)
            {
                lock (agency.Lock) agency.LifetimeScienceGenerated += data.Change;
            }

            AgencyCareer.ChangeScience(agency, before =>
            {
                client.ScienceChanges++;
                var total = (float)AgencyCareer.PossibleFunds(before + data.Change);
                LunaLog.Info($"[Agency] ScienceUpdate agency='{agency.Name}' player={client.PlayerName} before={before} after={total} reason={data.Reason}");
                return total;
            }, data.Reason ?? "science-update");
        }
    }
}
