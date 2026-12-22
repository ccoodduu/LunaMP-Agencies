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
            var info = sent.Info;
            info.Revision = 9;
            info.State = SharedClockState.Warping;
            info.Id = 7;
            info.Proposer = "Æsa";
            info.ProposedRate = 1000;
            info.Target = 99;
            info.Slowest = "Bob";
            info.Notice = SharedClockNotice.NoAnswer;
            info.NoticePlayers = new[] { "Bob", "Ærø" };
            info.Missing = new[] { "Cilla" };
            info.Segment = new ClockSegment { Start = 1, Time = 2, Rate = 3, Target = 4 };
            var received = factory.CreateNewMessageData<SharedClockStateMsgData>();
            Copy(sent, received);
            var copy = received.Info;
            Assert.AreEqual((info.Revision, info.State, info.Id, info.Proposer, info.ProposedRate, info.Target),
                (copy.Revision, copy.State, copy.Id, copy.Proposer, copy.ProposedRate, copy.Target));
            Assert.AreEqual((info.Slowest, info.Notice, info.Segment), (copy.Slowest, copy.Notice, copy.Segment));
            CollectionAssert.AreEqual(info.NoticePlayers, copy.NoticePlayers);
            CollectionAssert.AreEqual(info.Missing, copy.Missing);
        }
    }
}
