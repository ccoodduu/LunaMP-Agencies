using LmpCommon.Aboard;
using LmpCommon.Locks;
using LmpCommon.Message.Data.Aboard;
using LmpCommon.Message.Server;
using Server.Agency;
using Server.Client;
using Server.Context;
using Server.Server;
using System;
using System.Collections.Concurrent;
using System.Linq;

namespace Server.System
{
    /// <summary>
    /// Knows who is aboard which vessel, passes on where they are, and hands over the controls.
    /// </summary>
    public class AboardSystem
    {
        private static readonly ConcurrentDictionary<string, Guid> VesselOfPlayer = new ConcurrentDictionary<string, Guid>();

        public static void HandleState(ClientStructure client, AboardStateMsgData state)
        {
            if (!IsAboard(client.PlayerName, state.VesselId))
                Leave(client);
            if (state.VesselId == Guid.Empty) return;

            VesselOfPlayer[client.PlayerName] = state.VesselId;
            SendToOthersAboard(client, state.VesselId, state);
        }

        public static void Leave(ClientStructure client)
        {
            if (!VesselOfPlayer.TryRemove(client.PlayerName, out var vesselId)) return;

            var left = ServerContext.ServerMessageFactory.CreateNewMessageData<AboardStateMsgData>();
            left.VesselId = Guid.Empty;
            left.PlayerName = client.PlayerName;
            left.KerbalName = string.Empty;
            left.Posture = AboardPosture.Seated;
            SendToOthersAboard(client, vesselId, left);
        }

        public static void HandleHatch(ClientStructure client, AboardHatchMsgData hatch)
        {
            if (IsAboard(client.PlayerName, hatch.VesselId)) SendToOthersAboard(client, hatch.VesselId, hatch);
        }

        public static void HandleControlRequest(ClientStructure client, AboardControlRequestMsgData request)
        {
            if (!IsAboard(client.PlayerName, request.VesselId)) return;

            var pilot = LockSystem.LockQuery.GetControlLockOwner(request.VesselId);
            if (pilot != client.PlayerName)
                MessageQueuer.SendToClient<AboardSrvMsg>(ClientRetriever.GetClientByName(pilot), request);
        }

        public static void HandleControlAnswer(ClientStructure client, AboardControlAnswerMsgData answer)
        {
            var receiver = ClientRetriever.GetClientByName(answer.PlayerName);
            if (receiver == null || receiver == client || !IsAboard(receiver.PlayerName, answer.VesselId) ||
                !LockSystem.LockQuery.ControlLockBelongsToPlayer(answer.VesselId, client.PlayerName))
                return;

            if (answer.Granted && VesselOwnershipSystem.CanControl(receiver, answer.VesselId))
            {
                LockSystemSender.SendLockAcquireMessage(receiver, new LockDefinition(LockType.Control, receiver.PlayerName, answer.VesselId), true);
            }
            else
            {
                answer.Granted = false;
                MessageQueuer.SendToClient<AboardSrvMsg>(receiver, answer);
            }
        }

        private static bool IsAboard(string playerName, Guid vesselId) => VesselOfPlayer.TryGetValue(playerName, out var vessel) && vessel == vesselId;

        private static void SendToOthersAboard(ClientStructure client, Guid vesselId, AboardBaseMsgData data)
        {
            foreach (var other in ServerContext.Clients.Values.Where(c => c != client && c.Authenticated && IsAboard(c.PlayerName, vesselId)))
                MessageQueuer.SendToClient<AboardSrvMsg>(other, data);
        }
    }
}
