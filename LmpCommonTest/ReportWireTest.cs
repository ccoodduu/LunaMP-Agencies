using Lidgren.Network;
using LmpCommon.Message;
using LmpCommon.Message.Data.Report;
using LmpCommon.Message.Interface;
using LmpCommon.Report;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Linq;

namespace LmpCommonTest
{
    [TestClass]
    public class ReportWireTest
    {
        private static readonly NetClient Peer = new NetClient(new NetPeerConfiguration("report-wire"));

        private static T Copy<T>(T from) where T : class, IMessageData
        {
            var output = Peer.CreateMessage();
            from.Serialize(output);
            Assert.IsTrue(from.GetMessageSize() >= output.LengthBytes, "the size is calculated too small");
            output.Position = 0;
            var input = Peer.CreateIncomingMessage(NetIncomingMessageType.Data, output.ReadBytes(output.LengthBytes));
            input.LengthBits = output.LengthBits;
            var to = new ServerMessageFactory().CreateNewMessageData<T>();
            to.Deserialize(input);
            return to;
        }

        [TestMethod]
        public void MessagesArriveUnchanged()
        {
            var factory = new ServerMessageFactory();
            var request = factory.CreateNewMessageData<ReportRequestMsgData>();
            (request.ReportId, request.AskedBy, request.ServerTime, request.LeaveOutChat, request.StaysOnServer) = (7, "Æsa", 123456789012345, true, false);
            request.Players = new[] { "Bob", "Åse" };
            var asked = Copy(request);
            Assert.AreEqual((7, "Æsa", 123456789012345, true, false), (asked.ReportId, asked.AskedBy, asked.ServerTime, asked.LeaveOutChat, asked.StaysOnServer));
            CollectionAssert.AreEqual(request.Players, asked.Players);

            var piece = factory.CreateNewMessageData<ReportPartMsgData>();
            (piece.ReportId, piece.Owner, piece.State, piece.Number, piece.Count) = (7, "Åse", ReportPartState.Coming, 3, 1000);
            piece.Piece = Enumerable.Range(0, ReportRules.PieceBytes).Select(i => (byte)i).ToArray();
            var arrived = Copy(piece);
            Assert.AreEqual((7, "Åse", ReportPartState.Coming, 3, 1000), (arrived.ReportId, arrived.Owner, arrived.State, arrived.Number, arrived.Count));
            CollectionAssert.AreEqual(piece.Piece, arrived.Piece);
            piece.Piece = new byte[ReportRules.PieceBytes + 1];
            Assert.AreEqual(0, Copy(piece).Piece.Length, "too much is not read at all");

            var begin = factory.CreateNewMessageData<ReportBeginMsgData>();
            begin.Text = "Raketten er væk";
            Assert.AreEqual(begin.Text, Copy(begin).Text);
            var stored = factory.CreateNewMessageData<ReportStoredMsgData>();
            (stored.ReportId, stored.File) = (7, "report.zip");
            Assert.AreEqual((7, "report.zip"), (Copy(stored).ReportId, Copy(stored).File));
            var refused = factory.CreateNewMessageData<ReportRefusedMsgData>();
            refused.Seconds = 42;
            Assert.AreEqual(42, Copy(refused).Seconds);
            var chat = factory.CreateNewMessageData<ReportChatMsgData>();
            chat.LeaveOut = true;
            Assert.IsTrue(Copy(chat).LeaveOut);
        }
    }
}
