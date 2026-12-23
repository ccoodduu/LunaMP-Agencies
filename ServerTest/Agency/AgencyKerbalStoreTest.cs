using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Agency;
using Server.Context;
using Server.Settings.Definition;
using Server.Settings.Structures;
using Server.System;
using System;
using System.IO;
using System.Linq;
using System.Xml.Serialization;

namespace ServerTest.Agency
{
    [TestClass]
    [DoNotParallelize]
    public class AgencyKerbalStoreTest
    {
        private AgencyTestScope _scope;
        [TestInitialize]
        public void Setup() => _scope = new AgencyTestScope();
        [TestCleanup]
        public void Cleanup() => _scope.Dispose();

        private static Server.Agency.Agency Create(bool solo)
        {
            var identity = Guid.NewGuid().ToString("N");
            if (solo) return AgencySystem.EnsureSoloAgency(identity, "Pilot");
            var result = AgencySystem.CreateAgency("Agency " + identity, identity, "Pilot");
            Assert.IsTrue(result.Success, result.Message);
            return result.Agency;
        }

        [DataTestMethod]
        [DataRow(true, true, 0)]
        [DataRow(false, true, 0)]
        [DataRow(true, false, 4)]
        [DataRow(false, false, 4)]
        public void CreationInitializesSoloAndNamedRosters(bool solo, bool zero, int expectedCount)
        {
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = true;
            GeneralSettings.SettingsStore.AgencyZeroStartingKerbals = zero;
            var agency = Create(solo);
            var path = AgencyKerbalStore.KerbalsPath(agency.Id);
            Assert.IsTrue(Directory.Exists(path));
            Assert.AreEqual(expectedCount, Directory.GetFiles(path).Length);
            AgencyKerbalStore.EnsureDefaultRoster(agency.Id);
            GeneralSettings.SettingsStore.AgencyZeroStartingKerbals = !zero;
            AgencyKerbalStore.EnsureDefaultRoster(agency.Id);
            Assert.AreEqual(expectedCount, Directory.GetFiles(path).Length, "Later access and flag toggles must not reseed initialized rosters.");
        }

        [TestMethod]
        public void EachAgencyStartsWithKerbalsOfItsOwnName()
        {
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = true;
            GeneralSettings.SettingsStore.AgencyZeroStartingKerbals = false;
            var agencies = Enumerable.Range(0, 25).Select(i => Create(i % 2 == 0)).ToArray();
            AssertNoNameTwice(agencies);
            Assert.IsTrue(File.Exists(AgencyKerbalStore.KerbalPath(agencies[0].Id, "Jebediah Kerman")));

            var second = Directory.GetFiles(AgencyKerbalStore.KerbalsPath(agencies[1].Id)).Select(File.ReadAllText).ToArray();
            CollectionAssert.AreEquivalent(new[] { "Pilot", "Engineer", "Scientist", "Pilot" }, second.Select(Trait).ToArray());
            Assert.IsFalse(second.Any(text => text.Contains("Jebediah") || text.Contains("Bill") || text.Contains("Bob") || text.Contains("Valentina")));
        }

        private static void AssertNoNameTwice(params Server.Agency.Agency[] agencies)
        {
            var names = agencies.SelectMany(a => Directory.GetFiles(AgencyKerbalStore.KerbalsPath(a.Id))).Select(Path.GetFileNameWithoutExtension).ToArray();
            foreach (var name in names)
                Assert.AreEqual(1, names.Count(other => other.Contains(name.Replace(" Kerman", ""))), "KSP refuses a kerbal whose first name is in a known name: " + name);
        }

        /// <summary>The Default Agency of a new universe has the famous four, but its kerbals never fly.</summary>
        [TestMethod]
        public void TheFirstAgencyGetsTheFamousFourAndWhoLeavesItDoesNot()
        {
            GeneralSettings.SettingsStore.GameMode = LmpCommon.Enums.GameMode.Career;
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = true;
            GeneralSettings.SettingsStore.AgencyZeroStartingKerbals = false;
            GenerateGlobalKerbals();
            AgencyMigration.RunIfNeeded();
            AgencyKerbalStore.MigrateGlobalKerbalsIfNeeded();
            var group = AgencySystem.CreateAgency("Group", "ann", "Ann").Agency;
            Assert.IsTrue(File.Exists(AgencyKerbalStore.KerbalPath(group.Id, "Jebediah Kerman")));

            Assert.IsTrue(AgencySystem.LeaveAgency("ann", "Ann").Success);
            Assert.AreEqual(0, group.Members.Count);
            AssertNoNameTwice(group, AgencySystem.GetAgencyForPlayer("ann"));
        }

        [TestMethod]
        public void TheOldRosterGoesToOneAgencyAndTheCrewOfACraftToItsOwner()
        {
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = false;
            var small = Create(false);
            var large = Create(false);
            large.Members.Add(new Server.Agency.Agency.Member { UniqueId = "second", DisplayName = "Second" });
            GenerateGlobalKerbals();
            WriteGlobalKerbal();
            VesselStoreSystem.CurrentVessels[Guid.NewGuid()] = CommonAgencyTest.Craft("Bill Kerman");
            AgencyVesselMap.Set(VesselStoreSystem.CurrentVessels.Keys.Single(), small.Id);

            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = true;
            GeneralSettings.SettingsStore.AgencyZeroStartingKerbals = false;
            AgencyKerbalStore.MigrateGlobalKerbalsIfNeeded();
            Assert.IsTrue(File.Exists(AgencyKerbalStore.KerbalPath(small.Id, "Bill Kerman")));
            CollectionAssert.AreEquivalent(new[] { "Jebediah Kerman", "Bob Kerman", "Valentina Kerman", "Veteran" },
                Directory.GetFiles(AgencyKerbalStore.KerbalsPath(large.Id)).Select(Path.GetFileNameWithoutExtension).ToArray());
            Assert.AreEqual(5, Directory.GetFiles(AgencyKerbalStore.KerbalsPath(small.Id)).Length, "Bill and four new ones");
            AssertNoNameTwice(small, large);
        }

        /// <summary>A client empties the seat of a kerbal that is in no roster, and saves the craft like that.</summary>
        [TestMethod]
        public void TheCrewOfACraftSurvivesTheEndOfItsAgency()
        {
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = true;
            GeneralSettings.SettingsStore.AgencyZeroStartingKerbals = false;
            var group = AgencySystem.CreateAgency("Red", "ann", "Ann").Agency;
            group.Members.Add(new Server.Agency.Agency.Member { UniqueId = "ben", DisplayName = "Ben" });
            VesselStoreSystem.CurrentVessels[Guid.NewGuid()] = CommonAgencyTest.Craft("Jebediah Kerman");
            AgencyVesselMap.Set(VesselStoreSystem.CurrentVessels.Keys.Single(), group.Id);
            File.WriteAllText(AgencyKerbalStore.KerbalPath(group.Id, "Jebediah Kerman"), "name = Jebediah Kerman\nstate = Assigned\n");

            Assert.IsTrue(AgencySystem.DeleteAgency(group.Id, "console", true, true).Success);
            var owner = AgencySystem.GetAgencyForPlayer("ann");
            var member = AgencySystem.GetAgencyForPlayer("ben");
            StringAssert.Contains(File.ReadAllText(AgencyKerbalStore.KerbalPath(owner.Id, "Jebediah Kerman")), "Assigned");
            Assert.AreEqual(5, Directory.GetFiles(AgencyKerbalStore.KerbalsPath(owner.Id)).Length, "Four new ones and who is aboard");
            Assert.AreEqual(4, Directory.GetFiles(AgencyKerbalStore.KerbalsPath(member.Id)).Length);
            Assert.AreEqual("Solo-Ben", member.Name, "A player who is offline keeps the name");
            AssertNoNameTwice(owner, member);
        }

        /// <summary>Ben is docked to the station of Ann when he joins her group, so his kerbal sits in a craft that is hers.</summary>
        [TestMethod]
        public void AKerbalInTheCraftOfAnotherAgencySurvivesTheEndOfItsOwn()
        {
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = true;
            GeneralSettings.SettingsStore.AgencyZeroStartingKerbals = false;
            var group = AgencySystem.CreateAgency("Red", "ann", "Ann").Agency;
            var solo = AgencySystem.EnsureSoloAgency("ben", "Ben");
            var guest = Path.GetFileNameWithoutExtension(Directory.GetFiles(AgencyKerbalStore.KerbalsPath(solo.Id))[0]);
            VesselStoreSystem.CurrentVessels[Guid.NewGuid()] = CommonAgencyTest.Craft(guest);
            AgencyVesselMap.Set(VesselStoreSystem.CurrentVessels.Keys.Single(), group.Id);

            Assert.IsTrue(AgencySystem.AdminMoveMember("ben", group.Id).Success);
            Assert.IsNull(AgencySystem.GetAgency(solo.Id));
            Assert.IsTrue(File.Exists(AgencyKerbalStore.KerbalPath(group.Id, guest)));
        }

        [TestMethod]
        public void OneRosterForEverybodyHasTheNewestStateOfEachKerbal()
        {
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = true;
            GeneralSettings.SettingsStore.AgencyZeroStartingKerbals = false;
            GenerateGlobalKerbals();
            var first = Create(true);
            var second = Create(true);
            AgencyKerbalStore.MigrateGlobalKerbalsIfNeeded();
            File.WriteAllText(AgencyKerbalStore.KerbalPath(first.Id, "Jebediah Kerman"), "name = Jebediah Kerman\nstate = Assigned\n");

            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = false;
            AgencyKerbalStore.ReturnToGlobalRosterIfNeeded();
            Assert.AreEqual(8, Directory.GetFiles(KerbalSystem.KerbalsPath).Length);
            StringAssert.Contains(File.ReadAllText(Path.Combine(KerbalSystem.KerbalsPath, "Jebediah Kerman.txt")), "Assigned");
            Assert.IsFalse(File.Exists(MarkerPath));
            Assert.IsFalse(Directory.Exists(AgencyKerbalStore.KerbalsPath(first.Id)), "Otherwise the next change back would find old kerbals there");

            File.WriteAllText(Path.Combine(KerbalSystem.KerbalsPath, "Jebediah Kerman.txt"), "changed since");
            AgencyKerbalStore.ReturnToGlobalRosterIfNeeded();
            Assert.AreEqual("changed since", File.ReadAllText(Path.Combine(KerbalSystem.KerbalsPath, "Jebediah Kerman.txt")), "Only the first start after the change does this");

            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = true;
            AgencyKerbalStore.MigrateGlobalKerbalsIfNeeded();
            AssertNoNameTwice(first, second);
        }

        [TestMethod]
        public void AKerbalThatCameToTheAgencyStaysUsable()
        {
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = true;
            var agency = Create(true);
            var seenAsForeign = AgencyKerbalStore.AsForeign("name = Newcomer\ntype = Crew\nstate = Available\n");
            Assert.IsFalse(AgencyKerbalStore.IsOwnTakenForForeign(agency.Id, "Newcomer", seenAsForeign), "Not a kerbal of this agency");
            File.WriteAllText(AgencyKerbalStore.KerbalPath(agency.Id, "Newcomer"), "name = Newcomer\ntype = Crew\nstate = Assigned\n");
            Assert.IsTrue(AgencyKerbalStore.IsOwnTakenForForeign(agency.Id, "Newcomer", seenAsForeign));
            Assert.AreEqual("name = Newcomer\ntype = Crew\nstate = Available\n", AgencyKerbalStore.AsCrew(seenAsForeign));

            File.WriteAllText(AgencyKerbalStore.KerbalPath(agency.Id, "Stranded"), "name = Stranded\ntype = Unowned\n");
            Assert.IsFalse(AgencyKerbalStore.IsOwnTakenForForeign(agency.Id, "Stranded", "name = Stranded\ntype = Unowned\n"), "A rescue contract has kerbals nobody owns yet");
        }

        private static void GenerateGlobalKerbals()
        {
            Directory.CreateDirectory(KerbalSystem.KerbalsPath);
            KerbalSystem.GenerateDefaultKerbals();
        }

        private static string Trait(string kerbal) => kerbal.Split('\n').Single(line => line.StartsWith("trait = ")).Substring("trait = ".Length).Trim();

        [DataTestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void ZeroFlagWithoutPerAgencyModeDoesNotCreatePrivateRoster(bool solo)
        {
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = false;
            GeneralSettings.SettingsStore.AgencyZeroStartingKerbals = true;
            var agency = Create(solo);
            Assert.IsFalse(Directory.Exists(AgencyKerbalStore.KerbalsPath(agency.Id)));
        }

        [TestMethod]
        public void ExistingCustomAndEmptyRostersRemainAuthoritative()
        {
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = true;
            GeneralSettings.SettingsStore.AgencyZeroStartingKerbals = false;
            var custom = Guid.NewGuid();
            var empty = Guid.NewGuid();
            Directory.CreateDirectory(AgencyKerbalStore.KerbalsPath(custom));
            Directory.CreateDirectory(AgencyKerbalStore.KerbalsPath(empty));
            var recruit = AgencyKerbalStore.KerbalPath(custom, "Custom Recruit");
            File.WriteAllText(recruit, "name = Custom Recruit\ntrait = Engineer\n");
            AgencyKerbalStore.EnsureDefaultRoster(custom);
            AgencyKerbalStore.EnsureDefaultRoster(empty);
            Assert.AreEqual(1, Directory.GetFiles(AgencyKerbalStore.KerbalsPath(custom)).Length);
            Assert.AreEqual("name = Custom Recruit\ntrait = Engineer\n", File.ReadAllText(recruit));
            Assert.AreEqual(0, Directory.GetFiles(AgencyKerbalStore.KerbalsPath(empty)).Length);
        }

        [TestMethod]
        public void MissingLegacyRosterReceivesDefaultsEvenWhenZeroIsEnabled()
        {
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = false;
            var legacy = Create(false);
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = true;
            GeneralSettings.SettingsStore.AgencyZeroStartingKerbals = true;
            AgencyKerbalStore.EnsureDefaultRoster(legacy.Id);
            var path = AgencyKerbalStore.KerbalsPath(legacy.Id);
            CollectionAssert.AreEquivalent(new[] { "Jebediah Kerman.txt", "Bill Kerman.txt", "Bob Kerman.txt", "Valentina Kerman.txt" }, Array.ConvertAll(Directory.GetFiles(path), Path.GetFileName));
        }

        [TestMethod]
        public void GlobalMigrationPreservesCrewAndDoesNotFillInitializedEmptyAgency()
        {
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = false;
            var legacy = Create(false);
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = true;
            GeneralSettings.SettingsStore.AgencyZeroStartingKerbals = true;
            var empty = Create(true);
            Directory.CreateDirectory(KerbalSystem.KerbalsPath);
            var globalFile = Path.Combine(KerbalSystem.KerbalsPath, "Veteran.txt");
            File.WriteAllText(globalFile, "name = Veteran\nexperience = 15\n");
            AgencyKerbalStore.MigrateGlobalKerbalsIfNeeded();
            AgencyKerbalStore.EnsureDefaultRoster(legacy.Id);
            Assert.AreEqual("name = Veteran\nexperience = 15\n", File.ReadAllText(AgencyKerbalStore.KerbalPath(legacy.Id, "Veteran")));
            Assert.AreEqual(1, Directory.GetFiles(AgencyKerbalStore.KerbalsPath(legacy.Id)).Length);
            Assert.AreEqual(0, Directory.GetFiles(AgencyKerbalStore.KerbalsPath(empty.Id)).Length);
            Assert.IsTrue(File.Exists(globalFile), "Migration must not remove global crew.");
        }

        private static string MarkerPath => Path.Combine(ServerContext.AgenciesDirectory, ".kerbals-migrated");

        private static string WriteGlobalKerbal()
        {
            Directory.CreateDirectory(KerbalSystem.KerbalsPath);
            var globalFile = Path.Combine(KerbalSystem.KerbalsPath, "Veteran.txt");
            File.WriteAllText(globalFile, "name = Veteran\nexperience = 15\n");
            return globalFile;
        }

        [TestMethod]
        public void MigrationWritesMarkerWhenThereIsNoGlobalFolder()
        {
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = true;
            Assert.IsFalse(Directory.Exists(KerbalSystem.KerbalsPath));
            Assert.IsFalse(File.Exists(MarkerPath));
            AgencyKerbalStore.MigrateGlobalKerbalsIfNeeded();
            Assert.IsTrue(File.Exists(MarkerPath));
            Assert.IsTrue(AgencyKerbalStore.GlobalMigrationCompleted);
        }

        [TestMethod]
        public void MigrationWritesMarkerWhenTheGlobalFolderIsEmpty()
        {
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = true;
            Directory.CreateDirectory(KerbalSystem.KerbalsPath);
            AgencyKerbalStore.MigrateGlobalKerbalsIfNeeded();
            Assert.IsTrue(File.Exists(MarkerPath));
        }

        [TestMethod]
        public void FirstEverMigrationCopiesGlobalRosterIntoLegacyAgenciesAndWritesMarker()
        {
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = false;
            var legacy = Create(false);
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = true;
            GeneralSettings.SettingsStore.AgencyZeroStartingKerbals = true;
            WriteGlobalKerbal();
            Assert.IsFalse(File.Exists(MarkerPath));
            AgencyKerbalStore.MigrateGlobalKerbalsIfNeeded();
            Assert.IsTrue(File.Exists(MarkerPath));
            Assert.AreEqual("name = Veteran\nexperience = 15\n", File.ReadAllText(AgencyKerbalStore.KerbalPath(legacy.Id, "Veteran")));
            Assert.AreEqual(1, Directory.GetFiles(AgencyKerbalStore.KerbalsPath(legacy.Id)).Length);
        }

        [DataTestMethod]
        [DataRow(true, 0)]
        [DataRow(false, 4)]
        public void AfterMigrationBootInitializesFolderlessAgencyAsNewInsteadOfCopyingGlobalRoster(bool zero, int expectedCount)
        {
            // First correct boot: the universe is migrated and the marker written.
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = true;
            GeneralSettings.SettingsStore.AgencyZeroStartingKerbals = zero;
            var established = Create(false);
            var custom = AgencyKerbalStore.KerbalPath(established.Id, "Custom Recruit");
            File.WriteAllText(custom, "name = Custom Recruit\n");
            WriteGlobalKerbal();
            AgencyKerbalStore.MigrateGlobalKerbalsIfNeeded();
            Assert.IsTrue(File.Exists(MarkerPath));

            // A boot with per-agency kerbals off creates an agency with no Kerbals folder.
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = false;
            var late = Create(false);
            Assert.IsFalse(Directory.Exists(AgencyKerbalStore.KerbalsPath(late.Id)));

            // The next correct boot must not treat it as a legacy agency.
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = true;
            AgencyKerbalStore.MigrateGlobalKerbalsIfNeeded();
            var lateDir = AgencyKerbalStore.KerbalsPath(late.Id);
            Assert.IsTrue(Directory.Exists(lateDir));
            Assert.AreEqual(expectedCount, Directory.GetFiles(lateDir).Length);
            Assert.IsFalse(File.Exists(AgencyKerbalStore.KerbalPath(late.Id, "Veteran")), "The global roster must not be copied after the migration marker exists.");
            Assert.AreEqual("name = Custom Recruit\n", File.ReadAllText(custom), "Existing rosters stay untouched.");
        }

        [DataTestMethod]
        [DataRow(true, 0)]
        [DataRow(false, 4)]
        public void AfterMigrationEnsureDefaultRosterInitializesFolderlessAgencyAsNew(bool zero, int expectedCount)
        {
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = false;
            var late = Create(false);
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = true;
            GeneralSettings.SettingsStore.AgencyZeroStartingKerbals = zero;
            File.WriteAllText(MarkerPath, "migrated");
            AgencyKerbalStore.EnsureDefaultRoster(late.Id);
            Assert.AreEqual(expectedCount, Directory.GetFiles(AgencyKerbalStore.KerbalsPath(late.Id)).Length);
            GeneralSettings.SettingsStore.AgencyZeroStartingKerbals = !zero;
            AgencyKerbalStore.EnsureDefaultRoster(late.Id);
            Assert.AreEqual(expectedCount, Directory.GetFiles(AgencyKerbalStore.KerbalsPath(late.Id)).Length, "An initialized roster must not be reseeded.");
        }

        [TestMethod]
        public void SavedRecruitSurvivesAgencyReloadAndRepeatedAccess()
        {
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = true;
            GeneralSettings.SettingsStore.AgencyZeroStartingKerbals = true;
            var agency = Create(true);
            var recruit = AgencyKerbalStore.KerbalPath(agency.Id, "Hired Pilot");
            File.WriteAllText(recruit, "name = Hired Pilot\ntrait = Pilot\n");
            AgencyStore.Agencies.Clear();
            AgencyStore.LoadExistingAgencies();
            Assert.IsTrue(AgencyStore.Agencies.ContainsKey(agency.Id));
            GeneralSettings.SettingsStore.AgencyZeroStartingKerbals = false;
            AgencyKerbalStore.EnsureDefaultRoster(agency.Id);
            AgencyKerbalStore.EnsureDefaultRoster(agency.Id);
            Assert.AreEqual(1, Directory.GetFiles(AgencyKerbalStore.KerbalsPath(agency.Id)).Length);
            Assert.AreEqual("name = Hired Pilot\ntrait = Pilot\n", File.ReadAllText(recruit));
        }

        [TestMethod]
        public void OldSettingsRemainDefaultOffAndOptInRoundTrips()
        {
            Assert.IsFalse(new GeneralSettingsDefinition().AgencyZeroStartingKerbals);
            var serializer = new XmlSerializer(typeof(GeneralSettingsDefinition));
            using (var reader = new StringReader("<GeneralSettingsDefinition><AgencyKerbalsPerAgency>true</AgencyKerbalsPerAgency></GeneralSettingsDefinition>"))
                Assert.IsFalse(((GeneralSettingsDefinition)serializer.Deserialize(reader)).AgencyZeroStartingKerbals);
            using (var writer = new StringWriter())
            {
                serializer.Serialize(writer, new GeneralSettingsDefinition { AgencyZeroStartingKerbals = true });
                using (var reader = new StringReader(writer.ToString()))
                    Assert.IsTrue(((GeneralSettingsDefinition)serializer.Deserialize(reader)).AgencyZeroStartingKerbals);
            }
        }
    }
}
