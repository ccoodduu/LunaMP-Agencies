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

        [DataTestMethod]
        [DataRow("Mesa LaunchPad", "Mesa")]
        [DataRow("Mesa Runway", "Mesa")]
        [DataRow("Mesa Launch Pad 2", "Mesa")]
        [DataRow("Woomerang_Launch_Site", "Woomerang")]
        [DataRow("Desert_Airfield", "Desert")]
        [DataRow("LaunchPad", "LaunchPad")]
        [DataRow("Runway", "Runway")]
        [DataRow("Notepad City", "Notepad City")]
        [DataRow("KSC2", "KSC2")]
        public void TheSitesOfABaseShareTheRestOfTheirName(string site, string its) => Assert.AreEqual(its, AgencyLaunchSitePolicy.BaseOf(site));

        [DataTestMethod]
        [DataRow("LaunchPad", false)]
        [DataRow("Runway", false)]
        [DataRow("Cove_Launch_Site", false)]
        [DataRow("Crater_Launch_Site", false)]
        [DataRow("Desert_Airfield", false)]
        [DataRow("Desert_Launch_Site", false)]
        [DataRow("GlacierLake_Launch_Site", false)]
        [DataRow("Island_Airfield", false)]
        [DataRow("MahiMahi_Launch_Site", false)]
        [DataRow("Woomerang_Launch_Site", false)]
        [DataRow("Desert LaunchPad", true)]
        [DataRow("KSC2", true)]
        public void OwnBases_TheSitesOfKspAreNobodysBase(string site, bool isBase)
        {
            Assert.AreEqual(isBase, AgencyLaunchSitePolicy.IsBase(site));
            var ownedByOther = new Dictionary<string, Guid> { [site] = Guid.NewGuid() };
            Assert.AreEqual(!isBase, AgencyLaunchSitePolicy.CanLaunch(true, true, Guid.NewGuid(), site, ownedByOther, firstLaunchClaims: true, ownBases: true));
        }

        [TestMethod]
        public void OwnBases_TheSpaceCenterIsOpenAndABaseHasOneOwner()
        {
            Guid mine = Guid.NewGuid(), other = Guid.NewGuid();
            var map = new Dictionary<string, Guid> { ["Mesa Runway"] = other, ["LaunchPad"] = other };
            bool Can(Guid agency, string site) => AgencyLaunchSitePolicy.CanLaunch(true, true, agency, site, map, firstLaunchClaims: true, ownBases: true);

            Assert.IsTrue(Can(mine, "LaunchPad"), "Also when it was owned before the setting changed");
            Assert.IsTrue(Can(mine, "Runway"));
            Assert.IsTrue(Can(mine, "Coast LaunchPad"), "Nobody owns this base");
            Assert.IsFalse(Can(mine, "Mesa Runway"));
            Assert.IsFalse(Can(mine, "Mesa LaunchPad"), "The runway and the launch pad are one base");
            Assert.IsTrue(Can(other, "Mesa LaunchPad"));
            map["Coast LaunchPad"] = mine;
            Assert.IsTrue(Can(mine, "Coast Runway"));
            Assert.IsFalse(Can(other, "Coast Runway"));
            map["Mesa LaunchPad"] = mine;
            Assert.IsTrue(Can(mine, "Mesa LaunchPad"), "An admin can split a base");
            Assert.IsTrue(Can(other, "Mesa Runway"));
        }
    }
}
