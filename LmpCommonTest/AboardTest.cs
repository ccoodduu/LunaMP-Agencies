using Lidgren.Network;
using LmpCommon.Aboard;
using LmpCommon.Locks;
using LmpCommon.Message;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Aboard;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Server;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommonTest
{
    [TestClass]
    public class AboardTest
    {
        private static readonly string[] Crew = { "Jeb", "Bill", "Bob" };

        [TestMethod]
        public void APlayerKeepsTheKerbalElseGetsTheFirstFreeOne()
        {
            var players = new Dictionary<string, string> { ["Jeb"] = "Pilot", ["Bob"] = "Passenger" };
            string PlayerOf(string kerbal) => players.TryGetValue(kerbal, out var player) ? player : null;

            var nobody = new AvatarMemory();
            Assert.AreEqual("Bob", AvatarPolicy.Choose(Crew, "Bob", "Passenger", PlayerOf, nobody));
            Assert.AreEqual("Bill", AvatarPolicy.Choose(Crew, null, "Third", PlayerOf, nobody));
            Assert.AreEqual("Bill", AvatarPolicy.Choose(Crew, "Valentina", "Third", PlayerOf, nobody), "the old kerbal is not aboard");
            Assert.AreEqual("Bill", AvatarPolicy.Choose(Crew, "Jeb", "Third", PlayerOf, nobody), "somebody else was faster");
            players["Bill"] = "Third";
            Assert.IsNull(AvatarPolicy.Choose(Crew, null, "Fourth", PlayerOf, nobody), "more players than kerbals");
        }

        [TestMethod]
        public void APlayerWhoComesBackIsTheSameKerbalAgain()
        {
            var players = new Dictionary<string, string>();
            string PlayerOf(string kerbal) => players.TryGetValue(kerbal, out var player) ? player : null;
            var memory = new AvatarMemory();
            string ComesBack(string player) => AvatarPolicy.Choose(Crew, null, player, PlayerOf, memory);

            memory.Remember("Jeb", "Pilot");
            memory.Remember("Bill", "Passenger");
            memory.Remember("Valentina", "Passenger");
            Assert.AreEqual("Bill", ComesBack("Passenger"), "Valentina is in another vessel");
            Assert.AreEqual("Bob", ComesBack("Stranger"), "the two others come back too");
            memory.Remember("Bob", "Passenger");
            Assert.AreEqual("Bob", ComesBack("Passenger"), "the newest counts");
            Assert.AreEqual("Jeb", ComesBack("Stranger"), "better the kerbal of an absent player than none");

            memory.Remember("Bob", "Pilot");
            Assert.AreEqual("Bob", ComesBack("Pilot"));
            Assert.AreEqual("Bill", ComesBack("Passenger"), "Bob was somebody else since then");
            players["Bill"] = "Pilot";
            Assert.AreEqual("Jeb", ComesBack("Passenger"), "Bill is somebody else now");
        }

        [TestMethod]
        public void TheMemoryKeepsTheNewestKerbals()
        {
            var memory = new AvatarMemory();
            for (var i = 0; i <= AvatarMemory.MaxKerbals; i++) memory.Remember("Kerbal " + i, "Player");
            Assert.AreEqual((AvatarMemory.MaxKerbals, null, "Player"), (memory.All.Count, memory.PlayerOf("Kerbal 0"), memory.PlayerOf("Kerbal 1")));
        }

        [TestMethod]
        public void TheCameraKeySkipsTheKerbalsOfOthers()
        {
            string PlayerOf(string kerbal) => kerbal == "Bill" ? "Pilot" : kerbal == "Jeb" ? "Passenger" : null;

            Assert.AreEqual("Bob", AvatarPolicy.Next(Crew, "Jeb", "Passenger", PlayerOf));
            Assert.AreEqual("Jeb", AvatarPolicy.Next(Crew, "Bob", "Passenger", PlayerOf));
            Assert.AreEqual("Bill", AvatarPolicy.Next(new[] { "Bill", "Jeb" }, "Bill", "Pilot", PlayerOf), "nobody else is free");
        }

        /// <summary>
        /// The vessel that a pilot sends can be older than the last move of a passenger. It may not throw the passenger back.
        /// </summary>
        [TestMethod]
        public void AReceivedVesselOnlyMovesKerbalsThatAreNoPlayer()
        {
            var now = Seats(("Jeb", 1, 0), ("Bill", 2, 0), ("Bob", 2, 1), ("Val", 2, 2));
            var received = Seats(("Jeb", 2, 3), ("Bill", 1, 1), ("Bob", 2, -1), ("Newcomer", 2, 2));

            var changes = CrewSeating.Changes(now, received, "Jeb", kerbal => kerbal == "Jeb");
            Assert.AreEqual("Val leaves, Bill 1.1, Newcomer 2.2",
                string.Join(", ", changes.Select(c => c.Seat == null ? c.Kerbal + " leaves" : $"{c.Kerbal} {c.Seat.Value.Part}.{c.Seat.Value.Index}")));

            Assert.AreEqual(0, CrewSeating.Changes(now, Seats(("Bill", 2, 0), ("Bob", 2, 1), ("Val", 2, 2)), "Jeb", _ => true).Count,
                "the own kerbal stays aboard");
        }

        /// <summary>
        /// KSP removes the kerbal from the old part first and then refuses the full one, so it would be gone from the vessel.
        /// </summary>
        [TestMethod]
        public void AKerbalOnlyMovesToAFullPartWhenOneChangesPlaces()
        {
            bool Stays(string kerbal) => kerbal == "Jeb";

            Assert.IsTrue(CrewSeating.Fits(new[] { "Jeb" }, 2, Stays, out var changesPlaces));
            Assert.IsNull(changesPlaces);
            Assert.IsTrue(CrewSeating.Fits(new[] { "Jeb", "Bill" }, 2, Stays, out changesPlaces));
            Assert.AreEqual("Bill", changesPlaces);
            Assert.IsFalse(CrewSeating.Fits(new[] { "Jeb" }, 1, Stays, out changesPlaces));
            Assert.IsNull(changesPlaces);
        }

        /// <summary>
        /// KSP gives a kerbal without a possible seat no body, and that player could not look inside.
        /// </summary>
        [TestMethod]
        public void ASeatOfAnEarlierVesselIsForgotten()
        {
            CollectionAssert.AreEqual(new[] { 1, -1, -1, -1, 0 }, CrewSeating.PossibleSeats(new[] { 1, 2, 1, -1, 0 }, 2));
        }

        /// <summary>
        /// Outside the vessel nobody hears the players' own reports, so the received vessel is all there is.
        /// </summary>
        [TestMethod]
        public void OutsideTheVesselAlsoPlayersMove()
        {
            var changes = CrewSeating.Changes(Seats(("Jeb", 1, 0)), Seats(("Jeb", 2, -1)), "Bill", _ => false);
            Assert.AreEqual("Jeb 2", string.Join(", ", changes.Select(c => $"{c.Kerbal} {c.Seat?.Part}")));
        }

        [TestMethod]
        public void APlayerWhoStopsReportingIsNotAboardAnyMore()
        {
            var register = new AboardRegister();
            var vessel = Guid.NewGuid();
            var now = new DateTime(2026, 12, 22);
            register.Report("Bill", vessel, now);

            Assert.IsTrue(register.IsAboard("Bill", vessel, now.AddSeconds(9)));
            Assert.IsFalse(register.IsAboard("Bill", Guid.NewGuid(), now));
            Assert.IsFalse(register.IsAboard("Bill", vessel, now.AddSeconds(10)));
            Assert.IsTrue(register.Remove("Bill", out var left) && left == vessel);
            Assert.IsFalse(register.IsAboard("Bill", vessel, now));
        }

        /// <summary>
        /// A place is repeated, so a lost one does not matter. That a player left is said once, and without it the server would still
        /// count the player as aboard.
        /// </summary>
        [TestMethod]
        public void OnlyThatAPlayerLeftIsSentReliably()
        {
            var factory = new ClientMessageFactory();
            var state = factory.CreateNewMessageData<AboardStateMsgData>();
            var message = factory.CreateNew<AboardCliMsg>(state);
            state.VesselId = Guid.NewGuid();
            Assert.AreEqual(NetDeliveryMethod.UnreliableSequenced, message.NetDeliveryMethod);
            state.VesselId = Guid.Empty;
            Assert.AreEqual(NetDeliveryMethod.ReliableOrdered, message.NetDeliveryMethod);
        }

        [DataTestMethod]
        [DataRow(AboardPosture.Seated)]
        [DataRow(AboardPosture.Floating)]
        public void StateSurvivesTheWire(AboardPosture posture)
        {
            var state = new ClientMessageFactory().CreateNewMessageData<AboardStateMsgData>();
            state.VesselId = Guid.NewGuid();
            state.PlayerName = "Passenger";
            state.KerbalName = "Bill Kerman";
            state.PartFlightId = 4000000000;
            state.SeatIndex = 3;
            state.Posture = posture;
            for (var i = 0; i < 3; i++) state.Position[i] = i + 0.5f;
            for (var i = 0; i < 4; i++) state.Rotation[i] = i + 0.25f;

            var received = (AboardStateMsgData)OverTheWire(new ClientMessageFactory().CreateNew<AboardCliMsg>(state), new ClientMessageFactory()).Data;
            Assert.AreEqual(state.VesselId, received.VesselId);
            Assert.AreEqual(("Passenger", "Bill Kerman", 4000000000u, 3, posture),
                (received.PlayerName, received.KerbalName, received.PartFlightId, received.SeatIndex, received.Posture));
            if (posture == AboardPosture.Seated) return;
            CollectionAssert.AreEqual(state.Position, received.Position);
            CollectionAssert.AreEqual(state.Rotation, received.Rotation);
        }

        [TestMethod]
        public void ControlMessagesSurviveTheWire()
        {
            var factory = new ServerMessageFactory();
            var request = factory.CreateNewMessageData<AboardControlRequestMsgData>();
            request.VesselId = Guid.NewGuid();
            request.PlayerName = "Passenger";
            var receivedRequest = (AboardControlRequestMsgData)OverTheWire(factory.CreateNew<AboardSrvMsg>(request), factory).Data;
            Assert.AreEqual((request.VesselId, "Passenger"), (receivedRequest.VesselId, receivedRequest.PlayerName));

            var answer = factory.CreateNewMessageData<AboardControlAnswerMsgData>();
            answer.VesselId = request.VesselId;
            answer.PlayerName = "Passenger";
            answer.Granted = true;
            answer.TimeIsOver = true;
            var receivedAnswer = (AboardControlAnswerMsgData)OverTheWire(factory.CreateNew<AboardSrvMsg>(answer), factory).Data;
            Assert.AreEqual((request.VesselId, "Passenger", true, true),
                (receivedAnswer.VesselId, receivedAnswer.PlayerName, receivedAnswer.Granted, receivedAnswer.TimeIsOver));
        }

        [TestMethod]
        public void APilotWhoFliesKeepsTheControlsWithoutAnAnswer()
        {
            Assert.IsTrue(ControlRequest.SucceedsWithoutAnswer(askedAt: 100, touchedAt: 70), "nothing touched for a minute when the time is over");
            Assert.IsFalse(ControlRequest.SucceedsWithoutAnswer(askedAt: 100, touchedAt: 71));
            Assert.IsFalse(ControlRequest.SucceedsWithoutAnswer(askedAt: 100, touchedAt: 110), "touched during the countdown");
            Assert.AreEqual((30, 1, 0, 0), (ControlRequest.SecondsLeft(100, 100), ControlRequest.SecondsLeft(100, 129.5f),
                ControlRequest.SecondsLeft(100, 130), ControlRequest.SecondsLeft(100, 200)));
        }

        [TestMethod]
        public void TheMemorySurvivesTheWire()
        {
            var factory = new ServerMessageFactory();
            var memory = factory.CreateNewMessageData<AboardMemoryMsgData>();
            memory.Kerbals = new[] { "Jeb", "Bill" };
            memory.Players = new[] { "Pilot", "Passenger" };
            var received = (AboardMemoryMsgData)OverTheWire(factory.CreateNew<AboardSrvMsg>(memory), factory).Data;
            CollectionAssert.AreEqual(memory.Kerbals, received.Kerbals);
            CollectionAssert.AreEqual(memory.Players, received.Players);
        }

        [DataTestMethod]
        [DataRow(PropState.Held)]
        [DataRow(PropState.Loose)]
        [DataRow(PropState.Gone)]
        public void APropSurvivesTheWire(PropState state)
        {
            var factory = new ClientMessageFactory();
            var prop = factory.CreateNewMessageData<AboardPropMsgData>();
            prop.VesselId = Guid.NewGuid();
            prop.PlayerName = "Passenger";
            prop.PartFlightId = 4000000000;
            prop.Index = 5;
            prop.State = state;
            prop.AtPartFlightId = 7;
            for (var i = 0; i < 3; i++) prop.Position[i] = i + 0.5f;
            for (var i = 0; i < 4; i++) prop.Rotation[i] = i + 0.25f;

            var received = (AboardPropMsgData)OverTheWire(factory.CreateNew<AboardCliMsg>(prop), factory).Data;
            Assert.AreEqual((prop.VesselId, "Passenger", 4000000000u, 5, state),
                (received.VesselId, received.PlayerName, received.PartFlightId, received.Index, received.State));
            if (state != PropState.Loose) return;
            Assert.AreEqual(7u, received.AtPartFlightId);
            CollectionAssert.AreEqual(prop.Position, received.Position);
            CollectionAssert.AreEqual(prop.Rotation, received.Rotation);
        }

        [TestMethod]
        public void AHatchSurvivesTheWire()
        {
            var factory = new ServerMessageFactory();
            var hatch = factory.CreateNewMessageData<AboardHatchMsgData>();
            hatch.VesselId = Guid.NewGuid();
            hatch.PlayerName = "Pilot";
            hatch.PartFlightId = 4000000000;
            hatch.Index = 2;
            hatch.Open = true;
            var received = (AboardHatchMsgData)OverTheWire(factory.CreateNew<AboardSrvMsg>(hatch), factory).Data;
            Assert.AreEqual((hatch.VesselId, "Pilot", 4000000000u, 2, true),
                (received.VesselId, received.PlayerName, received.PartFlightId, received.Index, received.Open));
        }

        [TestMethod]
        public void TheOthersHearWhichVesselAKerbalBoarded()
        {
            var factory = new ServerMessageFactory();
            var removal = factory.CreateNewMessageData<VesselRemoveMsgData>();
            removal.VesselId = Guid.NewGuid();
            removal.AddToKillList = true;
            removal.Reason = "Kerbal boarded vessel";
            removal.BoardedVesselId = Guid.NewGuid();
            var received = (VesselRemoveMsgData)OverTheWire(factory.CreateNew<VesselSrvMsg>(removal), factory).Data;
            Assert.AreEqual((removal.VesselId, true, "Kerbal boarded vessel", removal.BoardedVesselId),
                (received.VesselId, received.AddToKillList, received.Reason, received.BoardedVesselId));
        }

        [TestMethod]
        public void AnOrderArrivesAsItWasSent()
        {
            var factory = new ServerMessageFactory();
            var order = factory.CreateNewMessageData<AboardOrderMsgData>();
            order.VesselId = Guid.NewGuid();
            order.PlayerName = "Engineer";
            order.Kind = OrderKind.Pump;
            order.PartFlightId = 4000000000;
            order.FromPartFlightId = 7;
            order.Index = -1;
            order.Name = "LiquidFuel";
            order.Value = "12.5";
            order.TargetVesselId = Guid.NewGuid();
            var received = (AboardOrderMsgData)OverTheWire(factory.CreateNew<AboardSrvMsg>(order), factory).Data;
            Assert.AreEqual((order.VesselId, "Engineer", OrderKind.Pump, 4000000000u, 7u, -1, "LiquidFuel", "12.5", order.TargetVesselId),
                (received.VesselId, received.PlayerName, received.Kind, received.PartFlightId, received.FromPartFlightId, received.Index, received.Name, received.Value,
                    received.TargetVesselId));
        }

        [TestMethod]
        public void ARideSurvivesTheWire()
        {
            var factory = new ServerMessageFactory();
            var ride = factory.CreateNewMessageData<AboardRideMsgData>();
            ride.VesselId = Guid.NewGuid();
            ride.PlayerName = "Pilot";
            ride.Kind = RideKind.GetOut;
            ride.OtherPlayer = "Passenger";
            ride.KerbalName = "Bill Kerman";
            ride.CraftName = "Mun Lander";
            ride.Refusal = RideRefusal.PaidCrew;
            ride.FromHome = true;
            var received = (AboardRideMsgData)OverTheWire(factory.CreateNew<AboardSrvMsg>(ride), factory).Data;
            Assert.AreEqual((ride.VesselId, "Pilot", RideKind.GetOut, "Passenger", "Bill Kerman", "Mun Lander", RideRefusal.PaidCrew, true),
                (received.VesselId, received.PlayerName, received.Kind, received.OtherPlayer, received.KerbalName, received.CraftName, received.Refusal, received.FromHome));
        }

        [TestMethod]
        public void OnlyTheEngineerOrdersWhatTheVesselDoes()
        {
            foreach (OrderKind kind in Enum.GetValues(typeof(OrderKind)))
            {
                var isTarget = kind == OrderKind.Target;
                Assert.AreEqual((isTarget || kind == OrderKind.Stage, !isTarget, isTarget), (AboardRoles.MayOrder(AboardRole.Pilot, kind), AboardRoles.MayOrder(AboardRole.Engineer, kind),
                    AboardRoles.MayOrder(AboardRole.Navigator, kind)), kind.ToString());
            }
        }

        [TestMethod]
        public void AVesselHasOnePlayerForEachRole()
        {
            var store = new LockStore();
            var query = new LockQuery(store);
            Guid one = Guid.NewGuid(), other = Guid.NewGuid();
            store.AddOrUpdateLock(new LockDefinition(LockType.Engineer, "Anna", one));
            store.AddOrUpdateLock(new LockDefinition(LockType.Navigator, "Anna", one));
            store.AddOrUpdateLock(new LockDefinition(LockType.Engineer, "Bob", one));
            store.AddOrUpdateLock(new LockDefinition(LockType.Engineer, "Anna", other));
            Assert.AreEqual(("Bob", "Anna", "Anna", null), (query.GetRolePlayer(LockType.Engineer, one), query.GetRolePlayer(LockType.Navigator, one),
                query.GetRolePlayer(LockType.Engineer, other), query.GetRolePlayer(LockType.Navigator, other)));
            Assert.IsTrue(query.LockBelongsToPlayer(LockType.Engineer, one, null, "Bob") && !query.LockBelongsToPlayer(LockType.Engineer, one, null, "Anna"));
            Assert.AreEqual(2, query.GetAllPlayerLocks("Anna").Count());
            store.RemoveLock(new LockDefinition(LockType.Engineer, "Bob", one));
            Assert.AreEqual((null, 2), (query.GetRolePlayer(LockType.Engineer, one), query.GetAllLocks().Count()));
        }

        private static IMessageBase OverTheWire(IMessageBase message, LmpCommon.Message.Base.FactoryBase factory)
        {
            var peer = new NetClient(new NetPeerConfiguration("aboard-wire"));
            var output = peer.CreateMessage();
            message.Serialize(output);
            Assert.IsTrue(message.GetMessageSize() >= output.LengthBytes);
            output.Position = 0;
            var input = peer.CreateIncomingMessage(NetIncomingMessageType.Data, output.ReadBytes(output.LengthBytes));
            input.LengthBits = output.LengthBits;
            return factory.Deserialize(input, 0);
        }

        private static Dictionary<string, CrewSeat> Seats(params (string Kerbal, int Part, int Index)[] seats) =>
            seats.ToDictionary(s => s.Kerbal, s => new CrewSeat((uint)s.Part, s.Index));
    }
}
