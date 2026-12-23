using LmpCommon.Agency;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;

namespace LmpCommonTest
{
    [TestClass]
    public class DeedPolicyTest
    {
        private static readonly Guid Mine = Guid.NewGuid();
        private static readonly Guid Theirs = Guid.NewGuid();

        [TestMethod]
        public void OnlyThePlayerWhoMovesTheVesselGetsTheReward()
        {
            Assert.IsFalse(DeedPolicy.IsDeedOfAnother("me", "me", Mine, Mine));
            Assert.IsTrue(DeedPolicy.IsDeedOfAnother("friend", "me", Mine, Mine));
        }

        [TestMethod]
        public void AVesselThatWasJustLaunchedHasNoMoverAndNoAgencyYet()
        {
            Assert.IsFalse(DeedPolicy.IsDeedOfAnother(null, "me", Guid.Empty, Mine));
            Assert.IsFalse(DeedPolicy.IsDeedOfAnother(string.Empty, "me", Guid.Empty, Mine));
        }

        [TestMethod]
        public void OfTwoMembersWhoMeetExactlyOneCountsIt()
        {
            Assert.AreNotEqual(DeedPolicy.IsMeetingOfAnother("Ann", "Bob", Mine, Mine), DeedPolicy.IsMeetingOfAnother("Bob", "Ann", Mine, Mine));
            Assert.AreNotEqual(DeedPolicy.IsMeetingOfAnother("Ann", "Bob", Guid.Empty, Mine), DeedPolicy.IsMeetingOfAnother("Bob", "Ann", Guid.Empty, Mine),
                "The agency of a new vessel is not known at once");
        }

        [TestMethod]
        public void WhoMeetsAnotherAgencyOrAVesselWithoutPilotCountsIt()
        {
            foreach (var other in new[] { "Ann", "Zoe" }) Assert.IsFalse(DeedPolicy.IsMeetingOfAnother(other, "Bob", Theirs, Mine));
            Assert.IsFalse(DeedPolicy.IsMeetingOfAnother(null, "Bob", Mine, Mine));
            Assert.IsFalse(DeedPolicy.IsMeetingOfAnother("Bob", "Bob", Mine, Mine));
        }

        [TestMethod]
        public void WhoeverIsNearAVesselThatNobodyFliesMovesItButDoesNotEarnForItsAgency()
        {
            Assert.IsTrue(DeedPolicy.IsDeedOfAnother("me", "me", Theirs, Mine));
            Assert.IsFalse(DeedPolicy.IsDeedOfAnother("me", "me", Mine, Mine));
        }
    }
}
