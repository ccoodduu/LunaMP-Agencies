using Lidgren.Network;
using LmpCommon.Message;
using LmpCommon.Message.Data.Warp;
using LmpCommon.Message.Interface;
using LmpCommon.Time;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LmpCommonTest
{
    [TestClass]
    public class SharedClockWireTest
    {
        private static readonly NetClient Peer = new NetClient(new NetPeerConfiguration("shared-clock-wire"));

        private static void Copy(IMessageData from, IMessageData to)
        {
            var output = Peer.CreateMessage();
            from.Serialize(output);
            Assert.IsTrue(from.GetMessageSize() >= output.LengthBytes, "the size is calculated too small");
            output.Position = 0;
            var input = Peer.CreateIncomingMessage(NetIncomingMessageType.Data, output.ReadBytes(output.LengthBytes));
            input.LengthBits = output.LengthBits;
            to.Deserialize(input);
        }

        [TestMethod]
        public void TheRequestArrivesUnchanged()
        {
            var factory = new ClientMessageFactory();
            var sent = factory.CreateNewMessageData<SharedClockRequestMsgData>();
            (sent.Action, sent.Id, sent.Rate, sent.Target) = (SharedClockAction.Propose, 7, 1000, 123456.5);
            var received = factory.CreateNewMessageData<SharedClockRequestMsgData>();
            Copy(sent, received);
            Assert.AreEqual((sent.Action, sent.Id, sent.Rate, sent.Target), (received.Action, received.Id, received.Rate, received.Target));
        }

        [TestMethod]
        public void TheStateArrivesUnchanged()
        {
            var factory = new ServerMessageFactory();
            var sent = factory.CreateNewMessageData<SharedClockStateMsgData>();
            sent.Revision = 9;
            sent.State = SharedClockState.Warping;
            sent.Id = 7;
            sent.Proposer = "Æsa";
            sent.ProposedRate = 1000;
            sent.Target = 99;
            sent.Slowest = "Bob";
            sent.Notice = SharedClockNotice.NoAnswer;
            sent.NoticePlayers = new[] { "Bob", "Ærø" };
            sent.Missing = new[] { "Cilla" };
            sent.Segment = new ClockSegment { Start = 1, Time = 2, Rate = 3, Target = 4 };
            var received = factory.CreateNewMessageData<SharedClockStateMsgData>();
            Copy(sent, received);
            Assert.AreEqual((sent.Revision, sent.State, sent.Id, sent.Proposer, sent.ProposedRate, sent.Target),
                (received.Revision, received.State, received.Id, received.Proposer, received.ProposedRate, received.Target));
            Assert.AreEqual((sent.Slowest, sent.Notice, sent.Segment), (received.Slowest, received.Notice, received.Segment));
            CollectionAssert.AreEqual(sent.NoticePlayers, received.NoticePlayers);
            CollectionAssert.AreEqual(sent.Missing, received.Missing);
        }
    }
}
