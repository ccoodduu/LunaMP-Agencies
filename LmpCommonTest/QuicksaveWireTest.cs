using Lidgren.Network;
using LmpCommon.Message;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Quicksave;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using LmpCommon.Quicksave;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;

namespace LmpCommonTest
{
    [TestClass]
    public class QuicksaveWireTest
    {
        private static readonly NetClient Peer = new NetClient(new NetPeerConfiguration("quicksave-wire"));
        private readonly ClientMessageFactory _client = new ClientMessageFactory();
        private readonly ServerMessageFactory _server = new ServerMessageFactory();

        private static T Copy<T>(T from, T to) where T : IMessageData
        {
            var output = Peer.CreateMessage();
            from.Serialize(output);
            Assert.IsTrue(from.GetMessageSize() >= output.LengthBytes, "the size is calculated too small");
            output.Position = 0;
            var input = Peer.CreateIncomingMessage(NetIncomingMessageType.Data, output.ReadBytes(output.LengthBytes));
            input.LengthBits = output.LengthBits;
            to.Deserialize(input);
            return to;
        }

        [TestMethod]
        public void MessagesArriveUnchanged()
        {
            var request = _client.CreateNewMessageData<QuicksaveRequestMsgData>();
            (request.Action, request.Id) = (QuicksaveAction.Decline, 7);
            var requested = Copy(request, _client.CreateNewMessageData<QuicksaveRequestMsgData>());
            Assert.AreEqual((request.Action, request.Id), (requested.Action, requested.Id));

            var capture = _server.CreateNewMessageData<QuicksaveCaptureMsgData>();
            capture.Id = 9;
            capture.Time = 1234567.25;
            var copied = Copy(capture, _server.CreateNewMessageData<QuicksaveCaptureMsgData>());
            Assert.AreEqual((9, 1234567.25), (copied.Id, copied.Time));

            var place = _client.CreateNewMessageData<QuicksavePlaceMsgData>();
            (place.Id, place.Time) = (9, 12345.5);
            place.Place = new PlayerPlace { Scene = PlaceScene.Flight, VesselId = Guid.NewGuid(), Kerbal = "Bjørn Kerman", Flies = true };
            var arrived = Copy(place, _client.CreateNewMessageData<QuicksavePlaceMsgData>());
            Assert.AreEqual((9, 12345.5, place.Place.ToString()), (arrived.Id, arrived.Time, arrived.Place.ToString()));

            var state = _server.CreateNewMessageData<QuicksaveStateMsgData>();
            state.Info = new GoBackInfo
            {
                Revision = 3, State = GoBackState.Proposed, Id = 2, Proposer = "Æsa", Missing = new[] { "Bob", "Cilla" }, Notice = QuicksaveNotice.Saved,
                NoticePlayers = new[] { "Ærø" }, Point = "(quicksave by Æsa)", SecondsAgo = 12.5
            };
            var copy = Copy(state, _server.CreateNewMessageData<QuicksaveStateMsgData>()).Info;
            Assert.AreEqual((3, GoBackState.Proposed, 2, "Æsa", QuicksaveNotice.Saved, "(quicksave by Æsa)", 12.5),
                (copy.Revision, copy.State, copy.Id, copy.Proposer, copy.Notice, copy.Point, copy.SecondsAgo));
            CollectionAssert.AreEqual(state.Info.Missing, copy.Missing);
            CollectionAssert.AreEqual(state.Info.NoticePlayers, copy.NoticePlayers);
        }

        /// <summary>The server makes the point when it has the places of all players, so a place may not overtake a vessel.</summary>
        [TestMethod]
        public void APlaceTravelsBehindTheVessels()
        {
            var vessel = _client.CreateNew<VesselCliMsg>(_client.CreateNewMessageData<VesselProtoMsgData>());
            var place = _client.CreateNew<QuicksaveCliMsg>(_client.CreateNewMessageData<QuicksavePlaceMsgData>());
            Assert.AreEqual((vessel.Channel, vessel.NetDeliveryMethod), (place.Channel, place.NetDeliveryMethod));
            Assert.AreEqual(NetDeliveryMethod.ReliableOrdered, place.NetDeliveryMethod);
        }
    }
}
