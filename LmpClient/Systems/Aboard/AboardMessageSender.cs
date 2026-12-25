using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Network;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Aboard;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Aboard;
using LmpCommon.Message.Interface;
using System;
using UnityEngine;

namespace LmpClient.Systems.Aboard
{
    public class AboardMessageSender : SubSystem<AboardSystem>, IMessageSender
    {
        public void SendMessage(IMessageData msg)
        {
            NetworkSender.QueueOutgoingMessage(MessageFactory.CreateNew<AboardCliMsg>(msg));
        }

        public void SendState(Guid vesselId, string kerbalName, CrewSeat seat, AboardPosture posture, Vector3 position, Quaternion rotation)
        {
            var state = Create<AboardStateMsgData>(vesselId);
            state.KerbalName = kerbalName ?? string.Empty;
            state.PartFlightId = seat.Part;
            state.SeatIndex = seat.Index;
            state.Posture = posture;
            for (var i = 0; i < 3; i++) state.Position[i] = position[i];
            for (var i = 0; i < 4; i++) state.Rotation[i] = rotation[i];
            SendMessage(state);
        }

        public void SendLeft() => SendState(Guid.Empty, null, new CrewSeat(0, -1), AboardPosture.Seated, Vector3.zero, Quaternion.identity);

        public void SendHatch(Guid vesselId, uint partFlightId, int index, bool open)
        {
            var hatch = Create<AboardHatchMsgData>(vesselId);
            hatch.PartFlightId = partFlightId;
            hatch.Index = index;
            hatch.Open = open;
            SendMessage(hatch);
        }

        public void SendProp(Guid vesselId, uint partFlightId, int index, PropState state, uint atPart, Vector3 position, Quaternion rotation)
        {
            var prop = Create<AboardPropMsgData>(vesselId);
            prop.PartFlightId = partFlightId;
            prop.Index = index;
            prop.State = state;
            prop.AtPartFlightId = atPart;
            for (var i = 0; i < 3; i++) prop.Position[i] = position[i];
            for (var i = 0; i < 4; i++) prop.Rotation[i] = rotation[i];
            SendMessage(prop);
        }

        public void SendControlRequest(Guid vesselId, AboardRole role)
        {
            var request = Create<AboardControlRequestMsgData>(vesselId);
            request.Role = role;
            SendMessage(request);
        }

        public AboardOrderMsgData CreateOrder(Guid vesselId, OrderKind kind)
        {
            var order = Create<AboardOrderMsgData>(vesselId);
            order.Kind = kind;
            order.PartFlightId = order.FromPartFlightId = 0;
            order.Index = -1;
            order.Name = order.Value = null;
            order.TargetVesselId = Guid.Empty;
            return order;
        }

        public void SendControlAnswer(Guid vesselId, string playerName, AboardRole role, bool granted, bool timeIsOver)
        {
            var answer = Create<AboardControlAnswerMsgData>(vesselId);
            answer.PlayerName = playerName;
            answer.Role = role;
            answer.Granted = granted;
            answer.TimeIsOver = timeIsOver;
            SendMessage(answer);
        }

        /// <param name="player">Who gets it. An invitation goes to all friends</param>
        public void SendRide(RideKind kind, Guid vesselId, string player, string kerbal = null, string craft = null, RideRefusal refusal = RideRefusal.None, bool fromHome = false)
        {
            var ride = Create<AboardRideMsgData>(vesselId);
            ride.Kind = kind;
            ride.OtherPlayer = player ?? string.Empty;
            ride.KerbalName = kerbal ?? string.Empty;
            ride.CraftName = craft ?? string.Empty;
            ride.Refusal = refusal;
            ride.FromHome = fromHome;
            SendMessage(ride);
        }

        private static T Create<T>(Guid vesselId) where T : AboardBaseMsgData
        {
            var data = NetworkMain.CliMsgFactory.CreateNewMessageData<T>();
            data.VesselId = vesselId;
            data.PlayerName = SettingsSystem.CurrentSettings.PlayerName;
            return data;
        }
    }
}
