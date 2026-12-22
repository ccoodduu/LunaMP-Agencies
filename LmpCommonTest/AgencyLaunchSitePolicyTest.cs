using LmpCommon.Agency;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;

namespace LmpCommonTest
{
    [TestClass]
    public class AgencyLaunchSitePolicyTest
    {
        [DataTestMethod]
        [DataRow(null, false)]
        [DataRow("", false)]
        [DataRow("   ", false)]
        [DataRow("LaunchPad", true)]
        [DataRow("Custom = Site ", true)]
        [DataRow("line\nbreak", false)]
        public void ExactIdValidation(string site, bool valid) => Assert.AreEqual(valid, AgencyLaunchSitePolicy.IsValidSiteId(site));

        [TestMethod]
        public void EnforcesLengthBound()
        {
            Assert.IsTrue(AgencyLaunchSitePolicy.IsValidSiteId(new string('x', AgencyLaunchSitePolicy.MaxSiteIdLength)));
            Assert.IsFalse(AgencyLaunchSitePolicy.IsValidSiteId(new string('x', AgencyLaunchSitePolicy.MaxSiteIdLength + 1)));
        }

        [TestMethod]
        public void EnabledPolicyRequiresReadyOwnExactAssignment_NoKscFallback()
        {
            var mine = Guid.NewGuid();
            var map = new Dictionary<string, Guid> { ["LaunchPad"] = mine, ["Runway"] = Guid.NewGuid() };
            Assert.IsTrue(AgencyLaunchSitePolicy.CanLaunch(false, false, Guid.Empty, null, null));
            Assert.IsFalse(AgencyLaunchSitePolicy.CanLaunch(true, false, mine, "LaunchPad", map));
            Assert.IsFalse(AgencyLaunchSitePolicy.CanLaunch(true, true, Guid.Empty, "LaunchPad", map));
            Assert.IsFalse(AgencyLaunchSitePolicy.CanLaunch(true, true, mine, "Runway", map));
            Assert.IsFalse(AgencyLaunchSitePolicy.CanLaunch(true, true, mine, "launchpad", map));
            Assert.IsFalse(AgencyLaunchSitePolicy.CanLaunch(true, true, mine, "Unassigned", map));
            Assert.IsFalse(AgencyLaunchSitePolicy.CanLaunch(true, true, mine, null, map));
            Assert.IsTrue(AgencyLaunchSitePolicy.CanLaunch(true, true, mine, "LaunchPad", map));
        }

        [TestMethod]
        public void FirstLaunchClaims_FreeSitesAreOpenAndOwnedSitesAreNot()
        {
            Guid mine = Guid.NewGuid(), other = Guid.NewGuid();
            var map = new Dictionary<string, Guid>();
            bool Can(Guid agency, string site) => AgencyLaunchSitePolicy.CanLaunch(true, true, agency, site, map, firstLaunchClaims: true);

            Assert.IsTrue(Can(mine, "LaunchPad"), "The very first launch must not need an admin");
            map["LaunchPad"] = other;
            Assert.IsFalse(Can(mine, "LaunchPad"), "Another agency owns it and the Runway is still free");
            Assert.IsTrue(Can(mine, "Runway"));
            map["Runway"] = mine;
            Assert.IsFalse(Can(mine, "LaunchPad"), "An agency with a site is nobody's guest");
            Assert.IsFalse(Can(mine, null));
            Assert.IsFalse(Can(Guid.Empty, "Runway"));
        }

        [TestMethod]
        public void FirstLaunchClaims_AgencyWithoutASiteIsAGuestWhenTheSpaceCenterIsTaken()
        {
            Guid first = Guid.NewGuid(), second = Guid.NewGuid(), third = Guid.NewGuid();
            var map = new Dictionary<string, Guid> { ["LaunchPad"] = first, ["Runway"] = second, ["Desert_Airfield"] = first };
            bool Can(string site) => AgencyLaunchSitePolicy.CanLaunch(true, true, third, site, map, firstLaunchClaims: true);

            Assert.IsTrue(Can("LaunchPad"));
            Assert.IsTrue(Can("Runway"));
            Assert.IsFalse(Can("Desert_Airfield"), "Not every player has this site, so nobody depends on it");
            map["Woomerang_Launch_Site"] = third;
            Assert.IsFalse(Can("LaunchPad"), "The guest found an own site");
        }
    }
}
