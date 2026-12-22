using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Agency;
using Server.Client;
using Server.Settings;
using Server.Settings.Definition;
using Server.Settings.Structures;
using System;
using System.Linq;
using System.Runtime.CompilerServices;

namespace ServerTest.Agency
{
    [TestClass]
    [DoNotParallelize]
    public class CommonAgencyTest
    {
        private AgencyTestScope _scope;

        [TestInitialize]
        public void Setup() => _scope = new AgencyTestScope();

        [TestCleanup]
        public void Cleanup() => _scope.Dispose();

        [TestMethod]
        public void WithoutTheSettingEveryNewPlayerGetsAnOwnAgency()
        {
            Assert.IsNull(AgencySystem.EnsureCommonAgency());
            Assert.IsTrue(Join("ann").IsSolo);
            Assert.AreNotSame(Join("ann"), Join("ben"));
        }

        [TestMethod]
        public void NewPlayersShareTheNamedAgencyAndTheFirstOneOwnsIt()
        {
            GeneralSettings.SettingsStore.AgencyForNewPlayers = " Our Base ";
            var agency = Join("ann");
            Assert.AreSame(agency, Join("ben"));
            Assert.AreSame(agency, Join("ann"));
            Assert.AreEqual("Our Base", agency.Name);
            Assert.AreEqual("ann", agency.OwnerUniqueId);
            CollectionAssert.AreEqual(new[] { "ann", "ben" }, agency.Members.Select(m => m.UniqueId).ToArray());
            Assert.AreEqual(1, AgencyStore.Agencies.Count);
        }

        [TestMethod]
        public void PlayersOfAnExistingUniverseKeepTheirAgency()
        {
            var solo = Join("ann");
            GeneralSettings.SettingsStore.AgencyForNewPlayers = "Our Base";
            Assert.AreSame(solo, Join("ann"));
            Assert.IsFalse(Join("ben").IsSolo);

            Assert.IsTrue(AgencySystem.LeaveAgency("ben", "ben").Success);
            Assert.IsTrue(Join("ben").IsSolo, "Who leaves the common agency is not pulled back in");
        }

        [TestMethod]
        public void TheUnusedDefaultAgencyBecomesTheCommonOneAndKeepsItsProgress()
        {
            GeneralSettings.SettingsStore.GameMode = LmpCommon.Enums.GameMode.Career;
            AgencyMigration.RunIfNeeded();
            var migrated = AgencySystem.GetAgencyByName(AgencyMigration.DefaultAgencyName);
            AgencySystem.SetAgencyFunds(migrated, 123456, "earlier play");

            GeneralSettings.SettingsStore.AgencyForNewPlayers = "Our Base";
            var agency = Join("ann");
            Assert.AreSame(migrated, agency);
            Assert.AreEqual("Our Base", agency.Name);
            Assert.AreEqual(123456, agency.Funds);
            Assert.AreEqual("ann", agency.OwnerUniqueId);
        }

        [TestMethod]
        public void ADefaultAgencyWithMembersIsNotTakenOver()
        {
            GeneralSettings.SettingsStore.GameMode = LmpCommon.Enums.GameMode.Career;
            AgencyMigration.RunIfNeeded();
            var inUse = AgencySystem.GetAgencyByName(AgencyMigration.DefaultAgencyName);
            Join("ann");
            Assert.IsTrue(AgencySystem.AdminMoveMember("ann", inUse.Id).Success);
            Assert.AreEqual("ann", inUse.OwnerUniqueId, "The first member manages an agency nobody was in");

            GeneralSettings.SettingsStore.AgencyForNewPlayers = "Our Base";
            Assert.AreNotSame(inUse, Join("ben"));
            Assert.AreEqual(AgencyMigration.DefaultAgencyName, inUse.Name);
        }

        [TestMethod]
        public void TheSettingFollowsWhenThePlayersRenameTheirAgency()
        {
            GeneralSettings.SettingsStore.AgencyForNewPlayers = "Our Base";
            var agency = Join("ann");
            Assert.IsTrue(AgencySystem.RenameAgency(agency.Id, "ann", "Team Rocket", isAdmin: false).Success);
            Assert.AreSame(agency, Join("ben"));
            Assert.AreEqual("Team Rocket", new GeneralSettings().Read().AgencyForNewPlayers);
        }

        [DataTestMethod]
        [DataRow("Solo-Ann")]
        [DataRow("A name that is much longer than an agency may have here")]
        public void AnInvalidNameIsIgnored(string name)
        {
            GeneralSettings.SettingsStore.AgencyForNewPlayers = name;
            Assert.IsTrue(Join("ann").IsSolo);
        }

        private static Server.Agency.Agency Join(string player)
        {
            // Its constructor needs a network connection.
            var client = (ClientStructure)RuntimeHelpers.GetUninitializedObject(typeof(ClientStructure));
            client.UniqueIdentifier = player;
            client.PlayerName = player;
            AgencySystem.AssignAgencyOnConnect(client);
            return AgencySystem.GetAgency(client.AgencyId);
        }
    }
}
