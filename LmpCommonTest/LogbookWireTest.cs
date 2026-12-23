using Lidgren.Network;
using LmpCommon.Logbook;
using LmpCommon.Message;
using LmpCommon.Message.Data.Logbook;
using LmpCommon.Message.Interface;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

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

        /// <summary>
        /// A number that does not exist would throw in the game, and a missing one would hide who did it.
        /// </summary>
        [TestMethod]
        public void EveryTranslationUsesTheSamePlaceholders()
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);
            while (folder != null && !Directory.Exists(Path.Combine(folder.FullName, "LmpClient", "Localization", "XML"))) folder = folder.Parent;
            var files = Directory.GetFiles(Path.Combine(folder.FullName, "LmpClient", "Localization", "XML"), "LogbookWindowText.xml", SearchOption.AllDirectories);
            Assert.IsTrue(files.Length >= 2);
            var english = new MissionLogText();
            foreach (var file in files)
            {
                var translated = XDocument.Parse(File.ReadAllText(file)).Root;
                foreach (var sentence in typeof(MissionLogText).GetProperties())
                {
                    CollectionAssert.AreEquivalent(Placeholders((string)sentence.GetValue(english)), Placeholders(translated.Element(sentence.Name).Value), $"{file} {sentence.Name}");
                }
            }
        }

        private static string[] Placeholders(string sentence) => Regex.Matches(sentence, "{.*?}").Cast<Match>().Select(m => m.Value).ToArray();
    }
}
