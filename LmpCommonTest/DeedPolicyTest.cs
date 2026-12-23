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
        public void WhoeverIsNearAVesselThatNobodyFliesMovesItButDoesNotEarnForItsAgency()
        {
            Assert.IsTrue(DeedPolicy.IsDeedOfAnother("me", "me", Theirs, Mine));
            Assert.IsFalse(DeedPolicy.IsDeedOfAnother("me", "me", Mine, Mine));
        }
    }
}
