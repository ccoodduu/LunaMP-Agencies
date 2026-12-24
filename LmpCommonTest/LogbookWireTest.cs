using Lidgren.Network;
using LmpCommon.Logbook;
using LmpCommon.Message;
using LmpCommon.Message.Data.Logbook;
using LmpCommon.Message.Interface;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;

namespace LmpCommonTest
{
    [TestClass]
    public class LogbookWireTest
    {
        private static readonly NetClient Peer = new NetClient(new NetPeerConfiguration("logbook-wire"));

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

        private static string Fields(object value) => string.Join("|", value.GetType().GetFields().Select(f => f.GetValue(value)));

        [TestMethod]
        public void GoalsAndTheirChangesArriveUnchanged()
        {
            var factory = new ServerMessageFactory();
            var sent = factory.CreateNewMessageData<LogbookGoalsMsgData>();
            sent.Goals = new[]
            {
                new Goal { Id = Guid.NewGuid(), Text = "Lav en base på Mun", Player = "Æsa", Done = true, DoneBy = "Bob", DoneTime = 12.5 },
                new Goal { Id = Guid.NewGuid(), Text = "Dock", Player = "Bob" }
            };
            var received = factory.CreateNewMessageData<LogbookGoalsMsgData>();
            Copy(sent, received);
            CollectionAssert.AreEqual(sent.Goals.Select(Fields).ToArray(), received.Goals.Select(Fields).ToArray());

            var clientFactory = new ClientMessageFactory();
            var change = clientFactory.CreateNewMessageData<LogbookGoalChangeMsgData>();
            (change.Action, change.GoalId, change.Text) = (GoalAction.Edit, Guid.NewGuid(), "Å");
            var receivedChange = clientFactory.CreateNewMessageData<LogbookGoalChangeMsgData>();
            Copy(change, receivedChange);
            Assert.AreEqual((change.Action, change.GoalId, change.Text), (receivedChange.Action, receivedChange.GoalId, receivedChange.Text));
        }

        [TestMethod]
        public void EntriesArriveUnchanged()
        {
            var factory = new ServerMessageFactory();
            var sent = factory.CreateNewMessageData<LogbookEntriesMsgData>();
            sent.FromStart = true;
            sent.Entries = new[]
            {
                new MissionLogEntry
                {
                    Kind = MissionLogKind.Docking, Time = 99.5, Agency = Guid.NewGuid(), Player = "Anna", OtherPlayer = "Bob", Subject = "Skib", OtherVessel = "Station",
                    Body = "Kerbin", Value = 7, First = true
                },
                new MissionLogEntry()
            };
            var received = factory.CreateNewMessageData<LogbookEntriesMsgData>();
            Copy(sent, received);
            Assert.IsTrue(received.FromStart);
            CollectionAssert.AreEqual(sent.Entries.Select(Fields).ToArray(), received.Entries.Select(Fields).ToArray());
        }
    }
}
