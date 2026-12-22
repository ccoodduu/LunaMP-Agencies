using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Agency;
using Server.Client;
using Server.Settings;
using Server.Settings.Definition;
using Server.Settings.Structures;
using Server.System;
using System;
using System.IO;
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
            new GeneralSettings().Edit(s => s.AgencyForNewPlayers = "Our Base");
            var agency = Join("ann");
            Assert.IsTrue(AgencySystem.RenameAgency(agency.Id, "ann", "Team Rocket", isAdmin: false).Success);
            Assert.AreSame(agency, Join("ben"));
            Assert.AreEqual("Team Rocket", new GeneralSettings().Read().AgencyForNewPlayers);
        }

        [TestMethod]
        public void RenamingBeforeTheRestartDoesNotUndoANewPreset()
        {
            GeneralSettings.SettingsStore.AgencyForNewPlayers = "Our Base";
            new GeneralSettings().Edit(s => s.AgencyForNewPlayers = "Our Base");
            var agency = Join("ann");
            ServerPresets.Apply("bases");
            Assert.IsTrue(AgencySystem.RenameAgency(agency.Id, "ann", "Team Rocket", isAdmin: false).Success);
            Assert.AreEqual("", new GeneralSettings().Read().AgencyForNewPlayers);
            Assert.AreSame(agency, Join("ben"), "Until the restart the common agency still counts");
        }

        /// <summary>
        /// In separate bases everybody starts alone and joins a group later. What already flies must not lose its owner or crew.
        /// </summary>
        [DataTestMethod]
        [DataRow("approved", 5)]
        [DataRow("moved by an admin", 5)]
        [DataRow("founds a group", 5)]
        public void TheCraftOfASoloPlayerComesAlongWithItsCrew(string how, int kerbals)
        {
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = true;
            GeneralSettings.SettingsStore.AgencyVesselOwnership = true;
            var solo = Join("ann");
            File.WriteAllText(AgencyKerbalStore.KerbalPath(solo.Id, "Hired Kerman"), "name = Hired Kerman\ntype = Crew\nstate = Assigned\n");
            var craft = Guid.NewGuid();
            VesselStoreSystem.CurrentVessels[craft] = Craft("Hired Kerman");
            AgencyVesselMap.Set(craft, solo.Id);
            var foreignCraft = Guid.NewGuid();
            AgencyVesselMap.Set(foreignCraft, Join("cat").Id);

            Server.Agency.Agency group;
            if (how == "founds a group") group = AgencySystem.CreateAgency("Red", "ann", "ann").Agency;
            else
            {
                group = AgencySystem.CreateAgency("Red", "ben", "ben").Agency;
                if (how == "approved")
                {
                    AgencySystem.PostJoinRequest(group.Id, "ann", "ann");
                    Assert.IsTrue(AgencySystem.ResolveJoinRequest(group.Id, "ben", "ann", approve: true, isAdmin: false).Success);
                }
                else Assert.IsTrue(AgencySystem.AdminMoveMember("ann", group.Id).Success);
            }

            Assert.IsNull(AgencySystem.GetAgency(solo.Id));
            Assert.AreEqual(group.Id, AgencyVesselMap.Get(craft).OwnerAgencyId);
            Assert.AreNotEqual(group.Id, AgencyVesselMap.Get(foreignCraft).OwnerAgencyId);
            StringAssert.Contains(File.ReadAllText(AgencyKerbalStore.KerbalPath(group.Id, "Hired Kerman")), "state = Assigned");
            Assert.AreEqual(kerbals, Directory.GetFiles(AgencyKerbalStore.KerbalsPath(group.Id)).Length, "Only the crew aboard comes along, or every new player would bring four kerbals");
        }

        internal static Server.System.Vessel.Classes.Vessel Craft(string pilot) => new Server.System.Vessel.Classes.Vessel(
            $"pid = {Guid.NewGuid():N}\nORBIT\n{{\nREF = 1\n}}\nPART\n{{\nname = mk1pod\nuid = 7\ncrew = {pilot}\n}}\n" +
            "ACTIONGROUPS\n{\n}\nDISCOVERY\n{\n}\nFLIGHTPLAN\n{\n}\nCTRLSTATE\n{\n}\nVESSELMODULES\n{\n}\n");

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
