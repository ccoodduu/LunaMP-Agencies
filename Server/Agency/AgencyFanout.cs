using LmpCommon.Enums;
using LmpCommon.Message.Data.ShareProgress;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Context;
using Server.Server;
using Server.Settings.Structures;
using System.Collections.Generic;
using System.Linq;

namespace Server.Agency
{
    /// <summary>
    /// Pushes existing ShareProgress* updates to all online members of an
    /// agency. Used when the server itself (e.g. an admin cheat or the
    /// owner-change flow) needs to mutate career state for every member.
    /// </summary>
    public static class AgencyFanout
    {
        private static bool ModeHasFundsAndReputation => GeneralSettings.SettingsStore.GameMode == GameMode.Career;
        private static bool ModeHasScience => GeneralSettings.SettingsStore.GameMode != GameMode.Sandbox;

        /// <summary>
        /// The new total for every member. Each one hears how many of the own changes are in it.
        /// </summary>
        public static void PushFundsToMembers(Agency agency, double funds, string reason)
        {
            if (agency == null || !ModeHasFundsAndReputation) return;
            foreach (var client in Members(agency)) SendFunds(client, funds, reason ?? "agency-sync");
        }

        public static void PushScienceToMembers(Agency agency, float science, string reason = "agency-sync")
        {
            if (agency == null || !ModeHasScience) return;
            foreach (var client in Members(agency)) SendScience(client, science, reason);
        }

        public static void PushReputationToMembers(Agency agency, float reputation, string reason = "agency-sync")
        {
            if (agency == null || !ModeHasFundsAndReputation) return;
            foreach (var client in Members(agency)) SendReputation(client, reputation, reason);
        }

        private static IEnumerable<ClientStructure> Members(Agency agency) => ServerContext.Clients.Values.Where(c => c.AgencyId == agency.Id);

        private static void SendFunds(ClientStructure client, double funds, string reason)
        {
            var msg = ServerContext.ServerMessageFactory.CreateNewMessageData<ShareProgressFundsMsgData>();
            msg.Funds = funds;
            msg.Reason = reason;
            msg.Change = 0;
            msg.Counted = client.FundsChanges;
            MessageQueuer.SendToClient<ShareProgressSrvMsg>(client, msg);
        }

        private static void SendScience(ClientStructure client, float science, string reason)
        {
            var msg = ServerContext.ServerMessageFactory.CreateNewMessageData<ShareProgressScienceMsgData>();
            msg.Science = science;
            msg.Reason = reason;
            msg.Change = 0;
            msg.Counted = client.ScienceChanges;
            MessageQueuer.SendToClient<ShareProgressSrvMsg>(client, msg);
        }

        private static void SendReputation(ClientStructure client, float reputation, string reason)
        {
            var msg = ServerContext.ServerMessageFactory.CreateNewMessageData<ShareProgressReputationMsgData>();
            msg.Reputation = reputation;
            msg.Reason = reason;
            msg.Change = 0;
            msg.Counted = client.ReputationChanges;
            MessageQueuer.SendToClient<ShareProgressSrvMsg>(client, msg);
        }

        /// <summary>
        /// Sends funds/science/reputation snapshots to a single client as
        /// <c>ShareProgress*MsgData</c> messages. The client handlers then call
        /// <c>Funding.Instance.SetFunds(...)</c> etc at runtime, which is
        /// authoritative even when KSP has already initialised those scenarios
        /// from the local <c>persistent.sfs</c>.
        ///
        /// Called right after <see cref="System.ScenarioSystem.SendScenarioModules"/>
        /// so the user sees correct numbers as soon as KSP reaches the space
        /// center, regardless of whether the scenario-apply path succeeded.
        /// </summary>
        public static void PushCareerToClient(ClientStructure client, Agency agency)
        {
            if (client == null || agency == null) return;

            if (ModeHasScience) SendScience(client, agency.Science, "agency-join-sync");
            if (!ModeHasFundsAndReputation) return;

            SendFunds(client, agency.Funds, "agency-join-sync");
            SendReputation(client, agency.Reputation, "agency-join-sync");
        }
    }
}
