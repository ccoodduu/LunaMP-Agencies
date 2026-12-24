using LmpCommon.Message.Data.ShareProgress;
using Server.Agency;
using Server.Client;
using Server.Log;
using System;

namespace Server.System
{
    public static class ShareReputationSystem
    {
        /// <summary>KSP's reputation goes from the negative of this to this</summary>
        private const float HighestReputation = 1000;

        public static void ReputationReceived(ClientStructure client, ShareProgressReputationMsgData data)
        {
            var agency = AgencySystem.GetAgency(client.AgencyId);
            if (agency == null)
            {
                LunaLog.Warning($"[Agency] Dropping reputation update from {client.PlayerName}: no agency assigned.");
                return;
            }

            client.ReputationChanges++;
            var total = Math.Clamp(agency.Reputation + data.Change, -HighestReputation, HighestReputation);
            LunaLog.Info($"[Agency] ReputationUpdate agency='{agency.Name}' player={client.PlayerName} before={agency.Reputation} after={total} reason={data.Reason}");

            AgencyScenarioUpdater.WriteReputation(agency.Id, total);
            AgencySystem.SetAgencyReputation(agency, total, data.Reason ?? "reputation-update");

            AgencyFanout.PushReputationToMembers(agency, total, data.Reason);
        }
    }
}
