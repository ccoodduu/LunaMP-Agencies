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
            Assert.AreEqual(MarkerRefusal.None, list.Set(open, "Ann", Ours, out _));
            Assert.AreEqual(MarkerRefusal.None, list.Set(secret, "Ann", Ours, out _));
            CollectionAssert.AreEqual(new[] { "Land here" }, list.SeenBy(Theirs).Select(m => m.Text).ToArray());

            // A player of another agency changes the text, and tries to take the marker from the others. The place, the player who set it and
            // who sees it stay.
            Assert.AreEqual(MarkerRefusal.None, list.Set(new SharedMarker { Id = open.Id, Text = "Land there", AgencyId = Theirs }, "Bob", Theirs, out _));
            var changed = list.SeenBy(Theirs).Single();
            Assert.AreEqual(("Land there", "Ann", "Bob", "Mun", 1.5), (changed.Text, changed.Player, changed.ChangedBy, changed.Body, changed.Latitude));
            Assert.AreEqual(2, list.SeenBy(Ours).Length);

            // The own agency can do that, and take the text back.
            list.Set(new SharedMarker { Id = open.Id, Text = "Land here", AgencyId = Ours }, "Ann", Ours, out _);
            Assert.AreEqual(0, list.SeenBy(Theirs).Length);
            Assert.AreEqual("", list.Markers[0].ChangedBy);
            list.Set(new SharedMarker { Id = open.Id, Text = "Land here" }, "Ann", Ours, out _);

            Assert.AreEqual(MarkerRefusal.Gone, list.Set(new SharedMarker { Id = secret.Id, Text = "Found it" }, "Bob", Theirs, out _));
            Assert.IsFalse(list.Remove(secret.Id, Theirs));
            Assert.IsTrue(list.Remove(open.Id, Theirs));
            Assert.AreEqual("Secret base", list.SeenBy(Ours).Single().Text);

            // A change that arrives after somebody removed the marker does not bring it back without a place.
            Assert.AreEqual(MarkerRefusal.Gone, list.Set(new SharedMarker { Id = open.Id, Text = "Too late" }, "Bob", Theirs, out _));
        }

        /// <summary>
        /// Nothing is saved or sent for a change that is none.
        /// </summary>
        [TestMethod]
        public void TheSameTextAgainIsNoChange()
        {
            var list = new MarkerList();
            var marker = Marker("Land here");
            list.Set(marker, "Ann", Ours, out var changed);
            Assert.IsTrue(changed);
            list.Set(marker, "Bob", Theirs, out changed);
            Assert.IsFalse(changed);
            list.Set(new SharedMarker { Id = marker.Id, Text = "Land there" }, "Bob", Theirs, out changed);
            Assert.IsTrue(changed);
            list.Set(Marker(""), "Bob", Theirs, out changed);
            Assert.IsFalse(changed);
        }

        [TestMethod]
        public void NobodySetsAMarkerForAnotherAgency()
        {
            var list = new MarkerList();
            Assert.AreEqual(MarkerRefusal.None, list.Set(Marker("Trap", Theirs), "Ann", Ours, out _));
            Assert.AreEqual(0, list.SeenBy(Theirs).Length);
            Assert.AreEqual(Ours, list.SeenBy(Ours).Single().AgencyId);
        }

        [TestMethod]
        public void AMarkerNeedsATextAndAPlace()
        {
            var list = new MarkerList();
            foreach (var (wrong, refusal) in new (Action<SharedMarker>, MarkerRefusal)[]
            {
                (m => m.Text = " \n", MarkerRefusal.NoText), (m => m.Latitude = double.NaN, MarkerRefusal.NoPlace),
                (m => m.Longitude = double.PositiveInfinity, MarkerRefusal.NoPlace), (m => m.Altitude = double.NaN, MarkerRefusal.NoPlace),
                (m => m.Id = Guid.Empty, MarkerRefusal.NoPlace), (m => m.Body = new string('x', 100), MarkerRefusal.NoPlace),
            })
            {
                var marker = Marker("x");
                wrong(marker);
                Assert.AreEqual(refusal, list.Set(marker, "Ann", Ours, out _));
            }

            Assert.AreEqual(MarkerRefusal.None, list.Set(Marker(new string('x', 500)), "Ann", Ours, out _));
            Assert.AreEqual(MarkerList.MaxLength, list.Markers[0].Text.Length);

            foreach (var (text, shown) in new[]
            {
                ("a\u2028b\u2029c\r\nd", "a b c  d"), ("\u202Eerobmun\u202C \u200Bone\uFEFF", "erobmun one"),
                (new string('x', MarkerList.MaxLength - 1) + "\U0001F680", new string('x', MarkerList.MaxLength - 1)),
            })
            {
                Assert.AreEqual(MarkerRefusal.None, list.Set(Marker(text), "Ann", Ours, out _));
                Assert.AreEqual(shown, list.Markers.Last().Text);
            }
            Assert.AreEqual(MarkerRefusal.NoText, list.Set(Marker("\u200B\u202E"), "Ann", Ours, out _));
        }

        /// <summary>
        /// Private markers count as well, and those of one player do not take the place of another.
        /// </summary>
        [TestMethod]
        public void NobodyUsesUpThePlacesOfTheOthers()
        {
            var list = new MarkerList();
            for (var i = 0; i < MarkerList.MaxPerPlayer; i++) Assert.AreEqual(MarkerRefusal.None, list.Set(Marker("x", Ours), "Ann", Ours, out _));
            Assert.AreEqual(MarkerRefusal.TooMany, list.Set(Marker("one too many"), "Ann", Ours, out _));
            var bobs = Marker("mine");
            Assert.AreEqual(MarkerRefusal.None, list.Set(bobs, "Bob", Theirs, out _));
            Assert.AreEqual(MarkerRefusal.None, list.Set(new SharedMarker { Id = bobs.Id, Text = "still mine" }, "Ann", Ours, out _), "a change is no new marker");

            for (var player = 0; list.Markers.Count < MarkerList.MaxCount; player++)
                for (var i = 0; i < MarkerList.MaxPerPlayer && list.Markers.Count < MarkerList.MaxCount; i++)
                    Assert.AreEqual(MarkerRefusal.None, list.Set(Marker("x"), "Player" + player, Theirs, out _));
            Assert.AreEqual(MarkerRefusal.ServerIsFull, list.Set(Marker("x"), "Cilla", Theirs, out _));

            // The private ones of an agency that ended, for example because Ann joined another one.
            list.RemoveOfGoneAgencies(agency => agency == Theirs);
            Assert.AreEqual(MarkerRefusal.None, list.Set(Marker("again"), "Ann", Theirs, out _));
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
            (marker.Player, marker.InSpace, marker.ChangedBy, marker.OwnerAgencyId) = ("Æsa", true, "Bø", Theirs);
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
            (one.Id, one.Text, one.Player, one.AgencyId, one.Body, one.ChangedBy, one.OwnerAgencyId, (one.Latitude, one.Longitude, one.Altitude, one.InSpace)),
            (other.Id, other.Text, other.Player, other.AgencyId, other.Body, other.ChangedBy, other.OwnerAgencyId, (other.Latitude, other.Longitude, other.Altitude, other.InSpace)));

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
