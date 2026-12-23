using Lidgren.Network;
using LmpCommon.Markers;
using LmpCommon.Message;
using LmpCommon.Message.Data.Marker;
using LmpCommon.Message.Interface;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;

namespace LmpCommonTest
{
    [TestClass]
    public class MarkerListTest
    {
        private static readonly Guid Ours = Guid.NewGuid();
        private static readonly Guid Theirs = Guid.NewGuid();

        private static SharedMarker Marker(string text, Guid agency = default) => new SharedMarker
        {
            Id = Guid.NewGuid(), Text = text, Body = "Mun", Latitude = 1.5, Longitude = -20, Altitude = 3000, AgencyId = agency
        };

        [TestMethod]
        public void EverybodyWhoSeesAMarkerChangesAndRemovesIt()
        {
            var list = new MarkerList();
            var open = Marker("  Land\nhere ");
            var secret = Marker("Secret base", Ours);
            Assert.IsTrue(list.Set(open, "Ann", Ours));
            Assert.IsTrue(list.Set(secret, "Ann", Ours));
            CollectionAssert.AreEqual(new[] { "Land here" }, list.SeenBy(Theirs).Select(m => m.Text).ToArray());

            // Another player changes the text. The place and the player who set it stay.
            Assert.IsTrue(list.Set(new SharedMarker { Id = open.Id, Text = "Land there" }, "Bob", Theirs));
            var changed = list.SeenBy(Theirs).Single();
            Assert.AreEqual(("Land there", "Ann", "Mun", 1.5), (changed.Text, changed.Player, changed.Body, changed.Latitude));

            Assert.IsFalse(list.Set(new SharedMarker { Id = secret.Id, Text = "Found it" }, "Bob", Theirs));
            Assert.IsFalse(list.Remove(secret.Id, Theirs));
            Assert.IsTrue(list.Remove(open.Id, Theirs));
            Assert.AreEqual("Secret base", list.SeenBy(Ours).Single().Text);

            // A change that arrives after somebody removed the marker does not bring it back without a place.
            Assert.IsFalse(list.Set(new SharedMarker { Id = open.Id, Text = "Too late" }, "Bob", Theirs));
        }

        [TestMethod]
        public void NobodySetsAMarkerForAnotherAgency()
        {
            var list = new MarkerList();
            Assert.IsTrue(list.Set(Marker("Trap", Theirs), "Ann", Ours));
            Assert.AreEqual(0, list.SeenBy(Theirs).Length);
            Assert.AreEqual(Ours, list.SeenBy(Ours).Single().AgencyId);
        }

        [TestMethod]
        public void AMarkerNeedsATextAndAPlace()
        {
            var list = new MarkerList();
            foreach (var wrong in new Action<SharedMarker>[]
            {
                m => m.Text = " \n", m => m.Body = "", m => m.Latitude = double.NaN, m => m.Longitude = double.PositiveInfinity, m => m.Altitude = double.NaN,
                m => m.Id = Guid.Empty
            })
            {
                var marker = Marker("x");
                wrong(marker);
                Assert.IsFalse(list.Set(marker, "Ann", Ours));
            }

            Assert.IsTrue(list.Set(Marker(new string('x', 500)), "Ann", Ours));
            Assert.AreEqual(MarkerList.MaxLength, list.Markers[0].Text.Length);
            while (list.Markers.Count < MarkerList.MaxCount) Assert.IsTrue(list.Set(Marker("x"), "Ann", Ours));
            Assert.IsFalse(list.Set(Marker("one too many"), "Ann", Ours));
        }

        /// <summary>
        /// A place on the ground turns with the planet, a place in space stays where it is while the planet turns below it.
        /// </summary>
        [TestMethod]
        public void OnlyAPlaceInSpaceKeepsStillWhileThePlanetTurns()
        {
            var ground = new SharedMarker { Longitude = SharedMarker.LongitudeToKeep(-74.5, 200, false) };
            Assert.AreEqual(-74.5, ground.LongitudeAt(200));
            Assert.AreEqual(-74.5, ground.LongitudeAt(290));

            var space = new SharedMarker { InSpace = true, Longitude = SharedMarker.LongitudeToKeep(-74.5, 200, true) };
            Assert.AreEqual(-74.5, space.LongitudeAt(200), 1e-9);
            Assert.AreEqual(-164.5, space.LongitudeAt(290), 1e-9);
            Assert.AreEqual(105.5, space.LongitudeAt(20), 1e-9);
        }

        [TestMethod]
        public void TheMessagesArriveUnchanged()
        {
            var server = new ServerMessageFactory();
            var sent = server.CreateNewMessageData<MarkerListMsgData>();
            var marker = Marker("Møn", Ours);
            (marker.Player, marker.InSpace) = ("Æsa", true);
            sent.Markers = new[] { marker, Marker("b") };
            var received = server.CreateNewMessageData<MarkerListMsgData>();
            Copy(sent, received);
            Assert.AreEqual(2, received.Markers.Length);
            AreEqual(marker, received.Markers[0]);

            var client = new ClientMessageFactory();
            var set = client.CreateNewMessageData<MarkerSetMsgData>();
            set.Marker = marker;
            var receivedSet = client.CreateNewMessageData<MarkerSetMsgData>();
            Copy(set, receivedSet);
            AreEqual(marker, receivedSet.Marker);

            var remove = client.CreateNewMessageData<MarkerRemoveMsgData>();
            remove.MarkerId = marker.Id;
            var receivedRemove = client.CreateNewMessageData<MarkerRemoveMsgData>();
            Copy(remove, receivedRemove);
            Assert.AreEqual(marker.Id, receivedRemove.MarkerId);
        }

        private static void AreEqual(SharedMarker one, SharedMarker other) => Assert.AreEqual(
            (one.Id, one.Text, one.Player, one.AgencyId, one.Body, (one.Latitude, one.Longitude, one.Altitude, one.InSpace)),
            (other.Id, other.Text, other.Player, other.AgencyId, other.Body, (other.Latitude, other.Longitude, other.Altitude, other.InSpace)));

        private static readonly NetClient Peer = new NetClient(new NetPeerConfiguration("marker-wire"));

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
    }
}
