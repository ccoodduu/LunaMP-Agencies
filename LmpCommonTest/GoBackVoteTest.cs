using LmpCommon.Quicksave;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;

namespace LmpCommonTest
{
    /// <summary>
    /// Going back to a quicksave needs everybody's consent.
    /// </summary>
    [TestClass]
    public class GoBackVoteTest
    {
        private readonly GoBackVote _vote = new GoBackVote();

        [TestInitialize]
        public void ThreePlayers()
        {
            foreach (var player in new[] { "A", "B", "C" }) _vote.Join(player);
        }

        [TestMethod]
        public void AllMustAccept()
        {
            Assert.IsTrue(_vote.Propose("B", 100));
            Assert.AreEqual((GoBackState.Proposed, "B"), (_vote.State, _vote.Proposer));
            CollectionAssert.AreEqual(new[] { "A", "C" }, _vote.Missing);
            Assert.IsTrue(_vote.Accept("C", _vote.Id));
            Assert.IsFalse(_vote.Accept("C", _vote.Id));
            Assert.IsFalse(_vote.Accept("A", _vote.Id - 1), "an answer to an older question");
            Assert.AreEqual(GoBackState.Proposed, _vote.State);
            Assert.IsTrue(_vote.Accept("A", _vote.Id));
            Assert.AreEqual(GoBackState.GoingBack, _vote.State);
            Assert.IsFalse(_vote.Propose("A", 101));
            Assert.IsFalse(_vote.Decline("A", _vote.Id), "too late");
        }

        [TestMethod]
        public void APlayerAloneConfirms()
        {
            _vote.Leave("A");
            _vote.Leave("C");
            Assert.IsTrue(_vote.Propose("B", 100));
            Assert.AreEqual(GoBackState.Proposed, _vote.State);
            CollectionAssert.AreEqual(new[] { "B" }, _vote.Missing);
            Assert.IsTrue(_vote.Accept("B", _vote.Id));
            Assert.AreEqual(GoBackState.GoingBack, _vote.State);
        }

        [TestMethod]
        public void APlayerAloneConfirmsAlsoWithTheKey()
        {
            _vote.Leave("A");
            _vote.Leave("C");
            _vote.Propose("B", 100);
            _vote.Join("A");
            Assert.IsTrue(_vote.Propose("B", 102));
            CollectionAssert.AreEqual(new[] { "A" }, _vote.Missing, "who joins meanwhile is asked too");
            Assert.IsTrue(_vote.Accept("A", _vote.Id));
            Assert.AreEqual(GoBackState.GoingBack, _vote.State);
        }

        [TestMethod]
        public void ProposingTheSameIsAConsent()
        {
            _vote.Propose("A", 100);
            Assert.IsFalse(_vote.Propose("A", 101));
            _vote.Propose("B", 101);
            CollectionAssert.AreEqual(new[] { "C" }, _vote.Missing);
            Assert.AreEqual("A", _vote.Proposer);
        }

        [DataTestMethod]
        [DataRow("C", QuicksaveNotice.Declined)]
        [DataRow("A", QuicksaveNotice.Withdrawn)]
        public void ANoEndsIt(string player, QuicksaveNotice notice)
        {
            _vote.Propose("A", 100);
            _vote.Accept("B", _vote.Id);
            Assert.IsTrue(_vote.Decline(player, _vote.Id));
            Assert.AreEqual((GoBackState.Idle, notice), (_vote.State, _vote.Notice));
            CollectionAssert.AreEqual(new[] { player }, _vote.NoticePlayers);
            Assert.AreEqual("", _vote.Proposer, "when the host goes back later, that is nobody's wish");

            _vote.Propose("A", 200);
            CollectionAssert.AreEqual(new[] { "B", "C" }, _vote.Missing, "a new question needs new answers");
        }

        [TestMethod]
        public void NoAnswerEndsIt()
        {
            _vote.Propose("A", 100);
            _vote.Accept("B", _vote.Id);
            Assert.IsFalse(_vote.Tick(100 + GoBackVote.AnswerSeconds - 1));
            Assert.IsTrue(_vote.Tick(100 + GoBackVote.AnswerSeconds));
            Assert.AreEqual((GoBackState.Idle, QuicksaveNotice.NoAnswer), (_vote.State, _vote.Notice));
            CollectionAssert.AreEqual(new[] { "C" }, _vote.NoticePlayers);
        }

        [TestMethod]
        public void NobodyGoesBackWithoutWhoLeavesBeforeTheAnswer()
        {
            _vote.Propose("A", 100);
            _vote.Accept("B", _vote.Id);
            Assert.IsTrue(_vote.Leave("C"));
            Assert.AreEqual((GoBackState.Idle, QuicksaveNotice.SomebodyAway), (_vote.State, _vote.Notice));
            CollectionAssert.AreEqual(new[] { "C" }, _vote.NoticePlayers);
        }

        [TestMethod]
        public void NobodyGoesBackWhenTheProposerIsGone()
        {
            _vote.Propose("A", 100);
            _vote.Leave("A");
            Assert.AreEqual((GoBackState.Idle, QuicksaveNotice.Withdrawn), (_vote.State, _vote.Notice));
        }

        [TestMethod]
        public void ANewcomerHasASay()
        {
            _vote.Propose("A", 100);
            _vote.Join("D");
            _vote.Accept("B", _vote.Id);
            _vote.Accept("C", _vote.Id);
            CollectionAssert.AreEqual(new[] { "D" }, _vote.Missing);
        }

        [TestMethod]
        public void APlaceIsWrittenAndRead()
        {
            var vessel = Guid.NewGuid();
            foreach (var place in new[]
            {
                new PlayerPlace(), new PlayerPlace { Scene = PlaceScene.TrackingStation },
                new PlayerPlace { Scene = PlaceScene.Flight, VesselId = vessel, Kerbal = "Bob; the Kerman", Flies = true },
                new PlayerPlace { Scene = PlaceScene.Flight, VesselId = vessel }
            })
            {
                var read = PlayerPlace.Parse(place.ToString());
                Assert.AreEqual((place.Scene, place.VesselId, place.Kerbal, place.Flies), (read.Scene, read.VesselId, read.Kerbal, read.Flies));
            }

            Assert.AreEqual(1, new PlayerPlace { Scene = PlaceScene.Flight, Kerbal = "Bob\nVessels = 7" }.ToString().Split('\n').Length);
            foreach (var nonsense in new[] { null, "", "7", "Somewhere", "Flight", "Flight; x; pilot; Bob" }) Assert.IsNull(PlayerPlace.Parse(nonsense), nonsense);
        }
    }
}
