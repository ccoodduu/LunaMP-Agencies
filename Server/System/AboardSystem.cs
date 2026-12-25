using LmpCommon.Aboard;
using LmpCommon.Locks;
using LmpCommon.Message.Data.Aboard;
using LmpCommon.Message.Data.Lock;
using LmpCommon.Message.Server;
using Server.Agency;
using Server.Client;
using Server.Context;
using Server.Server;
using Server.Settings.Structures;
using Server.Utilities;
using System;
using System.Linq;

namespace Server.System
{
    /// <summary>
    /// Knows who is aboard which vessel, passes on where they are, and hands over the controls.
    /// </summary>
    public class AboardSystem
    {
        private static readonly AboardRegister Register = new AboardRegister();
        private static readonly ChangeLimit Invitations = new ChangeLimit(1, TimeSpan.FromSeconds(3));
        private static readonly ChangeLimit Rides = new ChangeLimit(20, TimeSpan.FromSeconds(1));

        public static void HandleState(ClientStructure client, AboardStateMsgData state)
        {
            if (!IsAboard(client.PlayerName, state.VesselId))
                Leave(client);
            if (state.VesselId == Guid.Empty) return;

            Register.Report(client.PlayerName, state.VesselId, DateTime.UtcNow);
            if (!MayBe(client, state.KerbalName, state.VesselId)) state.KerbalName = string.Empty;
            SendToOthersAboard(client, state.VesselId, state);
        }

        public static void Leave(ClientStructure client)
        {
            if (!Register.Remove(client.PlayerName, out var vesselId)) return;

            foreach (var role in AboardRoles.ToGive) TakeBack(client.PlayerName, vesselId, role);
            var left = ServerContext.ServerMessageFactory.CreateNewMessageData<AboardStateMsgData>();
            left.VesselId = Guid.Empty;
            left.PlayerName = client.PlayerName;
            left.KerbalName = string.Empty;
            left.Posture = AboardPosture.Seated;
            SendToOthersAboard(client, vesselId, left);
        }

        public static void PassOn(ClientStructure client, AboardBaseMsgData data)
        {
            if (IsAboard(client.PlayerName, data.VesselId)) SendToOthersAboard(client, data.VesselId, data);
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
            if (receiver == null || receiver == client || !LockSystem.LockQuery.ControlLockBelongsToPlayer(answer.VesselId, client.PlayerName)) return;

            // The pilot can also take a role back from a player whose game hangs.
            var isTakenBack = !answer.Granted && answer.Role != AboardRole.Pilot;
            if (!isTakenBack && !IsAboard(receiver.PlayerName, answer.VesselId)) return;

            if (answer.Granted && VesselOwnershipSystem.CanControl(receiver, answer.VesselId))
            {
                LockSystemSender.SendLockAcquireMessage(receiver, new LockDefinition(AboardRoles.LockOf(answer.Role), receiver.PlayerName, answer.VesselId), true);
            }
            else
            {
                if (answer.Role != AboardRole.Pilot) TakeBack(receiver.PlayerName, answer.VesselId, answer.Role);
                answer.Granted = false;
                MessageQueuer.SendToClient<AboardSrvMsg>(receiver, answer);
            }
        }

        /// <summary>
        /// From the engineer or the navigator to the pilot, who simulates the vessel. The pilot tells the navigator about the target, and the
        /// engineer about the stages.
        /// </summary>
        public static void HandleOrder(ClientStructure client, AboardOrderMsgData order)
        {
            if (!IsAboard(client.PlayerName, order.VesselId)) return;

            string PlayerWith(AboardRole role) => LockSystem.LockQuery.GetLock(AboardRoles.LockOf(role), null, order.VesselId, null)?.PlayerName;
            if (!Enum.GetValues(typeof(AboardRole)).Cast<AboardRole>().Any(role => PlayerWith(role) == client.PlayerName && AboardRoles.MayOrder(role, order.Kind))) return;

            var pilot = PlayerWith(AboardRole.Pilot);
            var receiver = pilot != client.PlayerName ? pilot : PlayerWith(order.Kind == OrderKind.Target ? AboardRole.Navigator : AboardRole.Engineer);
            if (receiver != null && ClientRetriever.GetClientByName(receiver) is ClientStructure other) MessageQueuer.SendToClient<AboardSrvMsg>(other, order);
        }

        /// <summary>
        /// The game of the pilot decides who comes aboard, so this only brings the news to those who share kerbals and vessels.
        /// </summary>
        public static void HandleRide(ClientStructure client, AboardRideMsgData ride)
        {
            // Each of them can open a window in the game of somebody else.
            lock (Rides)
                if (!Rides.Allows(client.PlayerName, DateTime.UtcNow)) return;

            if (ride.Kind == RideKind.Invite)
            {
                lock (Invitations)
                    if (!Invitations.Allows(client.PlayerName, DateTime.UtcNow)) return;
                foreach (var friend in ServerContext.Clients.Values.Where(c => c != client && c.Authenticated && AreTogether(client, c) && !IsAboard(c.PlayerName, ride.VesselId)))
                    MessageQueuer.SendToClient<AboardSrvMsg>(friend, ride);
                return;
            }

            var other = ClientRetriever.GetClientByName(ride.OtherPlayer);
            var arrives = other != null && AreTogether(client, other);
            if (ride.Kind == RideKind.Ask && (!arrives || !LockSystem.LockQuery.ControlLockBelongsToPlayer(ride.VesselId, other.PlayerName)))
            {
                var refusal = ServerContext.ServerMessageFactory.CreateNewMessageData<AboardRideMsgData>();
                refusal.Kind = RideKind.Refuse;
                refusal.Refusal = RideRefusal.NobodyFlies;
                refusal.VesselId = ride.VesselId;
                refusal.PlayerName = ride.OtherPlayer;
                refusal.OtherPlayer = client.PlayerName;
                refusal.KerbalName = refusal.CraftName = string.Empty;
                refusal.FromHome = false;
                MessageQueuer.SendToClient<AboardSrvMsg>(client, refusal);
            }
            else if (arrives)
            {
                MessageQueuer.SendToClient<AboardSrvMsg>(other, ride);
            }
        }

        private static bool AreTogether(ClientStructure one, ClientStructure other) => RidePolicy.AreTogether(one.AgencyId == other.AgencyId,
            GeneralSettings.SettingsStore.AgencyVesselOwnership, GeneralSettings.SettingsStore.AgencyKerbalsPerAgency);

        /// <summary>
        /// Everybody hears of it, also the player who had the role
        /// </summary>
        private static void TakeBack(string playerName, Guid vesselId, AboardRole role)
        {
            var roleLock = new LockDefinition(AboardRoles.LockOf(role), playerName, vesselId);
            if (!LockSystem.ReleaseLock(roleLock)) return;

            var released = ServerContext.ServerMessageFactory.CreateNewMessageData<LockReleaseMsgData>();
            released.Lock = roleLock;
            released.LockResult = true;
            MessageQueuer.SendToAllClients<LockSrvMsg>(released);
        }

        internal static bool IsAboard(string playerName, Guid vesselId) => Register.IsAboard(playerName, vesselId, DateTime.UtcNow);

        /// <summary>
        /// The others seat the kerbal where the player reports it, so it has to be the player's, in a vessel the player may fly.
        /// </summary>
        private static bool MayBe(ClientStructure client, string kerbalName, Guid vesselId) =>
            LockSystem.LockQuery.GetAvatarPlayer(kerbalName) == client.PlayerName && VesselOwnershipSystem.CanControl(client, vesselId);

        private static void SendToOthersAboard(ClientStructure client, Guid vesselId, AboardBaseMsgData data)
        {
            foreach (var other in ServerContext.Clients.Values.Where(c => c != client && c.Authenticated && IsAboard(c.PlayerName, vesselId)))
                MessageQueuer.SendToClient<AboardSrvMsg>(other, data);
        }
    }
}
