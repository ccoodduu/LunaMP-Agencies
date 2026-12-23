using Lidgren.Network;
using LmpCommon.Maneuvers;
using LmpCommon.Message;
using LmpCommon.Message.Data.Vessel;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;

namespace LmpCommonTest
{
    [TestClass]
    public class PlannedManeuverTest
    {
        private static readonly PlannedManeuver[] Plan =
        {
            new PlannedManeuver(1234567.891234, 0, -12.5, 860.123456789),
            new PlannedManeuver(2345678.5, 1.25, 0, -300),
        };

        /// <summary>
        /// The server and every game write a plan into a vessel as text, and it must not change there.
        /// </summary>
        [TestMethod]
        public void TheSavedTextIsTheSamePlan()
        {
            foreach (var maneuver in Plan)
                Assert.AreEqual(maneuver, new PlannedManeuver(maneuver.TimeText, maneuver.BurnText));
            Assert.AreEqual(5, new PlannedManeuver(0, 3, 0, -4).Size);
        }

        /// <summary>
        /// Whether two plans differ decides what is sent, so every part of a node counts, but not what KSP rounds away.
        /// </summary>
        [TestMethod]
        public void EveryChangeOfANodeCounts()
        {
            Assert.IsTrue(PlannedManeuver.AreSame(Plan, new[] { new PlannedManeuver(1234567.891, 0, -12.5, 860.12345), Plan[1] }));
            Assert.IsFalse(PlannedManeuver.AreSame(Plan, new[] { Plan[0] }));
            foreach (var changed in new[]
            {
                new PlannedManeuver(2345679.5, 1.25, 0, -300), new PlannedManeuver(2345678.5, 1.26, 0, -300),
                new PlannedManeuver(2345678.5, 1.25, 0.01, -300), new PlannedManeuver(2345678.5, 1.25, 0, -300.01),
            })
                Assert.IsFalse(PlannedManeuver.AreSame(Plan, new[] { Plan[0], changed }));
        }

        [TestMethod]
        public void APlanWithTooManyNodesOrWithoutARealNumberIsNotValid()
        {
            Assert.IsTrue(PlannedManeuver.IsValid(Plan));
            Assert.IsTrue(PlannedManeuver.IsValid(new PlannedManeuver[PlannedManeuver.MaxCount]));
            Assert.IsFalse(PlannedManeuver.IsValid(new PlannedManeuver[PlannedManeuver.MaxCount + 1]));
            foreach (var wrong in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            {
                Assert.IsFalse(PlannedManeuver.IsValid(new[] { new PlannedManeuver(wrong, 0, 0, 1) }));
                Assert.IsFalse(PlannedManeuver.IsValid(new[] { new PlannedManeuver(1, 0, wrong, 1) }));
            }
        }

        /// <summary>
        /// The number of nodes is read before the nodes, and must not reserve memory for some that are not there.
        /// </summary>
        [TestMethod]
        public void AMessageThatPromisesMoreNodesThanItHasIsRefused()
        {
            var peer = new NetClient(new NetPeerConfiguration("flight-plan-count"));
            foreach (var count in new[] { int.MaxValue, 2, -1 })
            {
                var output = peer.CreateMessage();
                output.Write(new byte[16]);
                output.Write(0d);
                output.Write(count);
                output.Write(new byte[32]);
                output.Position = 0;
                var input = peer.CreateIncomingMessage(NetIncomingMessageType.Data, output.ReadBytes(output.LengthBytes));
                input.LengthBits = output.LengthBits;
                var data = new ClientMessageFactory().CreateNewMessageData<VesselFlightPlanMsgData>();
                Assert.ThrowsException<System.IO.InvalidDataException>(() => data.InternalDeserialize(input));
            }
        }

        [TestMethod]
        public void TheMessageArrivesUnchanged()
        {
            var peer = new NetClient(new NetPeerConfiguration("flight-plan-wire"));
            var factory = new ClientMessageFactory();
            var sent = factory.CreateNewMessageData<VesselFlightPlanMsgData>();
            sent.VesselId = Guid.NewGuid();
            sent.Maneuvers = Plan;
            var output = peer.CreateMessage();
            sent.Serialize(output);
            Assert.IsTrue(sent.GetMessageSize() >= output.LengthBytes, "the size is calculated too small");
            output.Position = 0;
            var input = peer.CreateIncomingMessage(NetIncomingMessageType.Data, output.ReadBytes(output.LengthBytes));
            input.LengthBits = output.LengthBits;
            var received = factory.CreateNewMessageData<VesselFlightPlanMsgData>();
            received.Deserialize(input);
            Assert.AreEqual(sent.VesselId, received.VesselId);
            CollectionAssert.AreEqual(Plan, received.Maneuvers);
        }
    }
}
