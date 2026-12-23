using LmpCommon.Message.Data.ShareProgress;
using LmpCommon.Message.Server;
using Server.Agency;
using Server.Client;
using Server.Log;
using Server.Server;

namespace Server.System
{
    public static class ShareAchievementsSystem
    {
        public static void AchievementsReceived(ClientStructure client, ShareProgressAchievementsMsgData data)
        {
            LunaLog.Debug($"Achievements data received: {data.Id}");

            var agency = AgencySystem.GetAgency(client.AgencyId);
            if (agency == null)
            {
                LunaLog.Warning($"[Agency] Dropping achievement from {client.PlayerName}: no agency assigned.");
                return;
            }

            AgencyScenarioUpdater.WriteAchievement(agency.Id, data);
            MessageQueuer.RelayMessageToAgency<ShareProgressSrvMsg>(client, agency.Id, data);

            // Leaderboard hook: claim "first to X" if this agency reports a
            // milestone no other agency has yet recorded. The achievement Id
            // is KSP's internal key, e.g. "RecoverFromOrbit:Mun" — using it
            // verbatim avoids any need to translate. Idempotent: the second
            // claim from the same agency is a no-op; claims from other
            // agencies after the holder don't displace it.
            AgencyAchievementRegistry.ClaimIfFirst(agency, data.Id, data.Details);
        }
    }
}
