using LmpCommon.Message.Data.ShareProgress;
using Server.Agency;
using Server.Client;
using Server.Log;

namespace Server.System
{
    public static class ShareReputationSystem
    {
        public static void ReputationReceived(ClientStructure client, ShareProgressReputationMsgData data)
        {
            var agency = AgencySystem.GetAgency(client.AgencyId);
            if (agency == null)
            {
                LunaLog.Warning($"[Agency] Dropping reputation update from {client.PlayerName}: no agency assigned.");
                return;
            }

            AgencyCareer.ChangeReputation(agency, before =>
            {
                client.ReputationChanges++;
                var total = AgencyCareer.PossibleReputation(before + data.Change);
                LunaLog.Info($"[Agency] ReputationUpdate agency='{agency.Name}' player={client.PlayerName} before={before} after={total} reason={data.Reason}");
                return total;
            }, data.Reason ?? "reputation-update");
        }
    }
}
