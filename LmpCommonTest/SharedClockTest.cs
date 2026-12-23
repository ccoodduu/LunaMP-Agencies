using LmpCommon.Time;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LmpCommonTest
{
    /// <summary>
    /// One player proposes a warp, the others accept, the slowest decides, and everybody has the same time all along.
    /// </summary>
    [TestClass]
    public class SharedClockTest
    {
        private const double Lead = SharedClock.LeadSeconds;
        private readonly SharedClock _clock = new SharedClock(5000);

        [TestInitialize]
        public void ThreePlayers()
        {
            foreach (var player in new[] { "A", "B", "C" }) _clock.Join(player);
        }

        private void Warp(double target = 0)
        {
            _clock.Propose("A", 1000, target, 100);
            _clock.Accept("B", _clock.Id, 100);
            _clock.Accept("C", _clock.Id, 100);
            Assert.AreEqual(SharedClockState.Warping, _clock.State);
        }

        [TestMethod]
        public void TheWarpStartsWhenTheLastPlayerAccepts()
        {
            Assert.IsTrue(_clock.Propose("A", 1000, 0, 100));
            CollectionAssert.AreEqual(new[] { "B", "C" }, _clock.Missing);
            _clock.Accept("C", _clock.Id, 101);
            Assert.AreEqual(SharedClockState.Proposed, _clock.State);
            Assert.AreEqual(1, _clock.Plan.RateAt(200));
            _clock.Accept("B", _clock.Id, 101);
            Assert.AreEqual(SharedClockState.Warping, _clock.State);
            Assert.AreEqual(5101 + Lead, _clock.Plan.TimeAt(101 + Lead), 1e-6, "the time does not jump at the start");
            Assert.AreEqual(5101 + Lead + 2000, _clock.Plan.TimeAt(103 + Lead), 1e-6);
        }

        [TestMethod]
        public void APlayerAloneWarpsAtOnce()
        {
            _clock.Leave("B", 0);
            _clock.Leave("C", 0);
            _clock.Propose("A", 50, 0, 0);
            Assert.AreEqual(50, _clock.Plan.RateAt(1));
        }

        [TestMethod]
        public void ADeclineEndsTheProposalAndNamesThePlayer()
        {
            _clock.Propose("A", 1000, 0, 100);
            Assert.IsTrue(_clock.Decline("C", _clock.Id, 101));
            Assert.AreEqual(SharedClockState.Idle, _clock.State);
            Assert.AreEqual(SharedClockNotice.Declined, _clock.Notice);
            CollectionAssert.AreEqual(new[] { "C" }, _clock.NoticePlayers);
        }

        [TestMethod]
        public void AProposalWithoutAnAnswerEnds()
        {
            _clock.Propose("A", 1000, 0, 100);
            _clock.Accept("B", _clock.Id, 101);
            Assert.IsFalse(_clock.Tick(99 + SharedClock.AnswerSeconds));
            Assert.IsTrue(_clock.Tick(100 + SharedClock.AnswerSeconds));
            Assert.AreEqual(SharedClockNotice.NoAnswer, _clock.Notice);
            CollectionAssert.AreEqual(new[] { "C" }, _clock.NoticePlayers);
        }

        [TestMethod]
        public void AnAnswerToAnOlderProposalCountsForNothing()
        {
            _clock.Propose("A", 1000, 0, 100);
            var old = _clock.Id;
            _clock.Decline("B", old, 101);
            _clock.Propose("C", 100, 0, 105);
            Assert.IsFalse(_clock.Accept("A", old, 106));
            Assert.IsFalse(_clock.Decline("A", old, 106));
            Assert.AreEqual(SharedClockState.Proposed, _clock.State);
        }

        [TestMethod]
        public void AskingToWarpAcceptsAnotherPlayersProposal()
        {
            _clock.Propose("A", 1000, 0, 100);
            _clock.Propose("B", 5, 0, 101);
            _clock.Accept("C", _clock.Id, 101);
            Assert.AreEqual("A", _clock.Proposer);
            Assert.AreEqual(1000, _clock.Plan.RateAt(102), "B only pressed the key once to say yes");
        }

        [TestMethod]
        public void TheProposerMayRaiseTheRateWhileTheOthersThink()
        {
            _clock.Propose("A", 5, 0, 100);
            var id = _clock.Id;
            _clock.Propose("A", 10, 0, 100.2);
            Assert.AreEqual(id, _clock.Id, "an answer that is on its way still counts");
            _clock.Accept("B", id, 101);
            _clock.Accept("C", id, 101);
            Assert.AreEqual(10, _clock.Plan.RateAt(102));
        }

        [TestMethod]
        public void TheSlowestDecidesTheRate()
        {
            Warp();
            Assert.IsTrue(_clock.Limit("B", 50, 110));
            Assert.AreEqual(50, _clock.Plan.RateAt(111));
            Assert.AreEqual("B", _clock.Slowest);
            Assert.IsFalse(_clock.Wish("C", 100, 112), "B is slower, so nothing changes for the players");
            Assert.IsTrue(_clock.Limit("B", 100000, 113));
            Assert.AreEqual(100, _clock.Plan.RateAt(114));
            Assert.AreEqual("C", _clock.Slowest);
        }

        [TestMethod]
        public void AVesselThatCannotWarpHoldsTheClockButKeepsTheConsent()
        {
            _clock.Limit("B", 1, 90);
            Warp();
            Assert.AreEqual(1, _clock.Plan.RateAt(105));
            Assert.AreEqual("B", _clock.Slowest);
            _clock.Limit("B", 1000, 110);
            Assert.AreEqual(1000, _clock.Plan.RateAt(111));
        }

        [TestMethod]
        public void OnePlayerStopsAllWithoutAJumpInTime()
        {
            Warp();
            var before = _clock.Plan.TimeAt(110 + Lead);
            Assert.IsTrue(_clock.Stop("B", _clock.Id, 110));
            Assert.AreEqual(SharedClockState.Idle, _clock.State);
            Assert.AreEqual(before, _clock.Plan.TimeAt(110 + Lead), 1e-6);
            Assert.AreEqual(before + 10, _clock.Plan.TimeAt(120 + Lead), 1e-6, "normal speed again");
            CollectionAssert.AreEqual(new[] { "B" }, _clock.NoticePlayers);
        }

        [TestMethod]
        public void TheWarpEndsExactlyAtItsTarget()
        {
            Warp(7000);
            var arrival = 100 + Lead + (7000 - (5100 + Lead)) / 1000;
            Assert.AreEqual(7000, _clock.Plan.TimeAt(arrival), 1e-6);
            Assert.AreEqual(7001, _clock.Plan.TimeAt(arrival + 1), 1e-6);
            Assert.AreEqual(1, _clock.Plan.RateAt(arrival + 0.01));
            Assert.IsFalse(_clock.Tick(arrival - 0.1));
            Assert.IsTrue(_clock.Tick(arrival + 0.1));
            Assert.AreEqual(SharedClockNotice.Arrived, _clock.Notice);
            Assert.AreEqual(7010, _clock.Plan.TimeAt(arrival + 10), 1e-6);
        }

        [TestMethod]
        public void TwoChangesInQuickSuccessionStayInOrder()
        {
            Warp();
            _clock.Limit("B", 50, 110);
            _clock.Limit("C", 10, 110.1);
            var last = _clock.Plan.TimeAt(108.99);
            for (var clock = 109.0; clock < 112; clock += 0.01)
            {
                var time = _clock.Plan.TimeAt(clock);
                Assert.IsTrue(time > last && time - last < 11, $"{last} to {time} at {clock}");
                last = time;
            }

            Assert.AreEqual(10, _clock.Plan.RateAt(111));
        }

        [TestMethod]
        public void APlayerWhoOnlyKnowsTheLatestSegmentHasTheSameTime()
        {
            Warp();
            _clock.Limit("B", 50, 110);
            var newcomer = new ClockPlan(_clock.Plan.Latest);
            Assert.AreEqual(_clock.Plan.TimeAt(111), newcomer.TimeAt(111), 1e-6);
        }

        [TestMethod]
        public void ANewcomerDuringAWarpDoesNotStopIt()
        {
            Warp();
            _clock.Join("D");
            Assert.AreEqual(1000, _clock.Plan.RateAt(120));
            _clock.Limit("D", 1, 120);
            Assert.AreEqual(1, _clock.Plan.RateAt(121));
        }

        [TestMethod]
        public void ThePlayerWhoLeavesNoLongerHoldsTheOthersBack()
        {
            _clock.Propose("A", 1000, 0, 100);
            _clock.Accept("B", _clock.Id, 101);
            _clock.Leave("C", 102);
            Assert.AreEqual(SharedClockState.Warping, _clock.State);
            _clock.Limit("B", 5, 103);
            _clock.Leave("B", 104);
            Assert.AreEqual(1000, _clock.Plan.RateAt(105));
            _clock.Leave("A", 106);
            Assert.AreEqual(SharedClockState.Idle, _clock.State);
            Assert.AreEqual(1, _clock.Plan.RateAt(107), "nobody is left to warp");
        }

        [TestMethod]
        public void TheProposalEndsWhenItsPlayerLeaves()
        {
            _clock.Propose("A", 1000, 0, 100);
            _clock.Leave("A", 101);
            Assert.AreEqual(SharedClockState.Idle, _clock.State);
            Assert.AreEqual(SharedClockNotice.Withdrawn, _clock.Notice);
        }

        [TestMethod]
        public void ARequestOutsideTheRulesIsIgnored()
        {
            Assert.IsFalse(_clock.Propose("A", 1, 0, 100), "normal speed is not a warp");
            Assert.IsFalse(_clock.Propose("X", 10, 0, 100), "an unknown player");
            Assert.IsFalse(_clock.Propose("A", 10, 5000, 100), "a target in the past");
            Assert.IsFalse(_clock.Wish("A", 1, 100), "nobody warps");
            Warp();
            Assert.IsFalse(_clock.Limit("A", double.NaN, 101));
            Assert.IsFalse(_clock.Wish("A", 0, 101));
            Assert.AreEqual(1000, _clock.Plan.RateAt(102));
        }

        [TestMethod]
        public void TheClockStandsStillUntilTheLastPlayerIsBack()
        {
            var clock = new SharedClock(5000);
            clock.Hold(new[] { "A", "B" }, 5010, 10);
            Assert.AreEqual(SharedClockState.Holding, clock.State);
            clock.Join("A");
            Assert.IsFalse(clock.Propose("A", 1000, 0, 40), "nobody warps meanwhile");
            Assert.IsTrue(clock.Back("A", 50));
            Assert.IsFalse(clock.Back("A", 50));
            Assert.IsFalse(clock.Back("C", 50), "nobody waits for a stranger");
            CollectionAssert.AreEqual(new[] { "B" }, clock.Missing);
            Assert.AreEqual((5010.0, 0.0), (clock.Plan.TimeAt(60), clock.Plan.RateAt(60)));

            clock.Join("B");
            Assert.IsTrue(clock.Back("B", 60));
            Assert.AreEqual((SharedClockState.Idle, SharedClockNotice.Resumed), (clock.State, clock.Notice));
            Assert.AreEqual(0, clock.NoticePlayers.Length);
            Assert.AreEqual(5010, clock.Plan.TimeAt(60 + Lead), 1e-6, "everybody hears it before the clock runs");
            Assert.AreEqual(5015, clock.Plan.TimeAt(65 + Lead), 1e-6);
        }

        [TestMethod]
        public void TheClockRunsAgainWithoutAPlayerWhoDoesNotComeBack()
        {
            var clock = new SharedClock(5000);
            clock.Hold(new[] { "A", "B" }, 5010, 10);
            clock.Join("A");
            Assert.IsFalse(clock.GoOn("A", 20), "only who is back may decide");
            clock.Back("A", 20);
            clock.Leave("A", 21);
            Assert.AreEqual(SharedClockState.Holding, clock.State, "a lost connection does not start the clock");
            Assert.IsFalse(clock.Tick(10 + SharedClock.HoldSeconds - 1));
            Assert.IsTrue(clock.Tick(10 + SharedClock.HoldSeconds));
            CollectionAssert.AreEqual(new[] { "B" }, clock.NoticePlayers);
            Assert.AreEqual(1, clock.Plan.RateAt(200));

            clock.Hold(new[] { "A", "B" }, 5300, 300);
            clock.Join("A");
            clock.Back("A", 310);
            Assert.IsTrue(clock.GoOn("A", 311));
            Assert.AreEqual(1, clock.Plan.RateAt(312));
        }

        [TestMethod]
        public void PhysicsRunsFasterWithEverybodysConsent()
        {
            _clock.Limit("B", 1, 90); // B is in the air. That does not matter here.
            Assert.IsTrue(_clock.Propose("A", 4, 0, 100, physics: true));
            Assert.IsTrue(_clock.Describe(1).Physics);
            _clock.Accept("B", _clock.Id, 100);
            _clock.Accept("C", _clock.Id, 100);
            Assert.AreEqual((4.0, true), (_clock.Plan.RateAt(101), _clock.Plan.IsPhysicsAt(101)));
            Assert.AreEqual(5100 + Lead + 40, _clock.Plan.TimeAt(110 + Lead), 1e-6);

            Assert.IsTrue(_clock.PhysicsLimit("C", 2, 111), "a computer that is too slow");
            Assert.AreEqual((2.0, "C"), (_clock.Plan.RateAt(112), _clock.Slowest));
            _clock.Stop("B", _clock.Id, 120);
            Assert.AreEqual((1.0, false), (_clock.Plan.RateAt(121), _clock.Plan.IsPhysicsAt(121)));
        }

        [TestMethod]
        public void PhysicsIsNeverFasterThanKspAllows()
        {
            _clock.Leave("B", 0);
            _clock.Leave("C", 0);
            _clock.PhysicsLimit("A", 1000, 0);
            _clock.Propose("A", 1000, 0, 0, physics: true);
            Assert.AreEqual(SharedClock.MaxPhysicsRate, _clock.Plan.RateAt(1));
        }

        [TestMethod]
        public void AWarpThatWaitsForAVesselInTheAirMakesRoomForFasterPhysics()
        {
            Warp();
            Assert.IsFalse(_clock.Propose("B", 3, 0, 101, physics: true), "not while everybody is on rails");
            _clock.Limit("B", 1, 110);
            Assert.IsTrue(_clock.Propose("B", 3, 0, 111, physics: true));
            Assert.AreEqual((SharedClockState.Proposed, "B"), (_clock.State, _clock.Proposer));
            CollectionAssert.AreEqual(new[] { "A", "C" }, _clock.Missing);
            Assert.AreEqual(1, _clock.Plan.RateAt(200));
        }
    }
}
