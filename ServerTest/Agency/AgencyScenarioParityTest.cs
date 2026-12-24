using LmpCommon.Message.Data.ShareProgress;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using LunaConfigNode.CfgNode;
using Server.Agency;
using Server.System;
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ServerTest.Agency
{
    [TestClass]
    [DoNotParallelize]
    public class AgencyScenarioParityTest
    {
        private Guid agency;
        private Guid other;

        private AgencyTestScope _scope;

        [TestInitialize]
        public void Setup()
        {
            _scope = new AgencyTestScope();
            agency = Guid.NewGuid();
            other = Guid.NewGuid();
            AgencyScenarioStore.EnsureBaselineForAgency(agency, 0, 0, 0);
            AgencyScenarioStore.EnsureBaselineForAgency(other, 0, 0, 0);
        }

        [TestCleanup]
        public void Cleanup()
        {
            AgencyScenarioStore.RemoveAgency(agency);
            AgencyScenarioStore.RemoveAgency(other);
            _scope.Dispose();
        }

        [TestMethod]
        public async Task BracedRawUploadsApplyContractAndCrewMigrations()
        {
            await AgencyScenarioUpdater.RawConfigNodeInsertOrUpdate(agency, "Funding", "{\nname = Funding\nfunds = 123\n}");
            Assert.AreEqual("123", AgencyScenarioStore.GetOrNull(agency, "Funding").GetValue("funds").Value);
            await AgencyScenarioUpdater.RawConfigNodeInsertOrUpdate(agency, "ContractSystem", LegacyContracts);
            AssertCanonicalContracts();
            await AgencyScenarioUpdater.RawConfigNodeInsertOrUpdate(agency, "ProgressTracking", BracedProgress);
            AssertCrewDeduped();
        }

        [TestMethod]
        public void LoadingBracedAgencyScenariosMigratesArchivesAndDuplicateCrew()
        {
            var path = AgencyScenarioStore.AgencyScenariosPath(agency);
            Directory.CreateDirectory(path);
            File.WriteAllText(Path.Combine(path, "ContractSystem.txt"), LegacyContracts);
            File.WriteAllText(Path.Combine(path, "ProgressTracking.txt"), BracedProgress);
            AgencyScenarioStore.LoadForAgency(agency);
            AssertCanonicalContracts();
            AssertCrewDeduped();
            AgencyScenarioStore.BackupAgency(agency);
            AgencyScenarioStore.RemoveAgency(agency);
            AgencyScenarioStore.LoadForAgency(agency);
            AssertCanonicalContracts();
            AssertCrewDeduped();
        }

        /// <summary>
        /// Universes from before agencies had milestones of their own have one common file. Nobody may be paid again for what is in it.
        /// </summary>
        [TestMethod]
        public void TheFirstOwnMilestoneOfAnAgencyComesOnTopOfTheCommonOnes()
        {
            var common = new ConfigNode("name = ProgressTracking\nProgress\n{\nFirstLaunch\n{\ncompleted = 5\n}\nKerbin\n{\nreached = 6\n}\n}\n") { Name = "ProgressTracking" };
            ScenarioStoreSystem.CurrentScenarios["ProgressTracking"] = common;
            var before = common.ToString();
            AgencyScenarioStore.RemoveAgency(agency); // it is older than the milestones of agencies

            Report(agency, "Kerbin", "reached = 6\nOrbit\n{\ncompleted = 20\n}\n");

            Assert.AreEqual("5", Milestone(agency, "FirstLaunch").GetValue("completed").Value);
            Assert.AreEqual("20", Milestone(agency, "Kerbin", "Orbit").GetValue("completed").Value);
            Assert.AreEqual(before, common.ToString(), "The other agencies did not reach this");
        }

        [TestMethod]
        public void ANewAgencyInAnOlderUniverseHasNoMilestones()
        {
            ScenarioStoreSystem.CurrentScenarios["ProgressTracking"] =
                new ConfigNode("name = ProgressTracking\nProgress\n{\nFirstLaunch\n{\ncompleted = 5\n}\n}\n") { Name = "ProgressTracking" };
            var fresh = Guid.NewGuid();
            AgencyScenarioStore.EnsureBaselineForAgency(fresh, 0, 0, 0);
            Assert.IsNull(Milestone(fresh, "FirstLaunch"), "It would never be paid for its first launch");

            Report(fresh, "Kerbin", "reached = 6\n");
            Assert.IsNull(Milestone(fresh, "FirstLaunch"));
            Assert.IsNotNull(Milestone(fresh, "Kerbin"));
            AgencyScenarioStore.RemoveAgency(fresh);
        }

        /// <summary>
        /// The second report was on its way before its sender knew of the first one.
        /// </summary>
        [TestMethod]
        public void AReportThatLacksWhatAnotherMemberReachedTakesNothingAway()
        {
            Report(agency, "Kerbin", "reached = 6\nOrbit\n{\ncompletedManned = 20\nvessel\n{\nname = First\n}\n}\nFlyby\n{\nreached = 21\n}\n");
            Report(agency, "Kerbin", "reached = 7\nLanding\n{\ncompletedUnmanned = 22\n}\nOrbit\n{\nreached = 23\nvessel\n{\nname = Second\n}\n}\n");

            Assert.AreEqual("6", Milestone(agency, "Kerbin").GetValue("reached").Value);
            Assert.AreEqual("20", Milestone(agency, "Kerbin", "Orbit").GetValue("completedManned").Value);
            Assert.AreEqual("First", Milestone(agency, "Kerbin", "Orbit").GetNode("vessel").Value.GetValue("name").Value);
            Assert.AreEqual("21", Milestone(agency, "Kerbin", "Flyby").GetValue("reached").Value);
            Assert.AreEqual("22", Milestone(agency, "Kerbin", "Landing").GetValue("completedUnmanned").Value);
        }

        [TestMethod]
        public void AReportThatIsFurtherReplacesTheKnownStateAndKeepsTheRest()
        {
            Report(agency, "Kerbin", "reached = 6\nOrbit\n{\nreached = 8\n}\nFlyby\n{\ncompleted = 21\n}\n");
            Report(agency, "Kerbin", "completed = 30\nOrbit\n{\ncompletedManned = 29\nvessel\n{\nname = Second\n}\n}\n");

            Assert.AreEqual("30", Milestone(agency, "Kerbin").GetValue("completed").Value);
            Assert.AreEqual("29", Milestone(agency, "Kerbin", "Orbit").GetValue("completedManned").Value);
            Assert.AreEqual("Second", Milestone(agency, "Kerbin", "Orbit").GetNode("vessel").Value.GetValue("name").Value);
            Assert.AreEqual("21", Milestone(agency, "Kerbin", "Flyby").GetValue("completed").Value);
        }

        /// <summary>
        /// KSP offers contracts by whether a crew was there, and writes "completed" when both happened.
        /// </summary>
        [TestMethod]
        public void WithAndWithoutCrewIsCompletedInBothWays()
        {
            Report(agency, "Kerbin", "reached = 6\nOrbit\n{\ncompletedUnmanned = 20\n}\n");
            Report(agency, "Kerbin", "reached = 6\nOrbit\n{\ncompletedManned = 25\n}\n");

            var orbit = Milestone(agency, "Kerbin", "Orbit");
            Assert.AreEqual("20", orbit.GetValue("completed").Value);
            Assert.IsNull(orbit.GetValue("completedUnmanned"));
            Assert.IsNull(orbit.GetValue("completedManned"));
        }

        [TestMethod]
        public void TheHigherRecordCounts()
        {
            Report(agency, "RecordsAltitude", "reached = 6\nrecord = 9000.5\n");
            Report(agency, "RecordsAltitude", "reached = 7\nrecord = 800\n");
            Assert.AreEqual("9000.5", Milestone(agency, "RecordsAltitude").GetValue("record").Value);

            Report(agency, "RecordsAltitude", "reached = 8\nrecord = 12000\n");
            Assert.AreEqual("12000", Milestone(agency, "RecordsAltitude").GetValue("record").Value);
        }

        /// <summary>
        /// KSP stops reading at a part that it does not know, and a count of zero makes a part free.
        /// </summary>
        [TestMethod]
        public void ExperimentalPartsOfAnOlderServerAreCleanedUp()
        {
            void Load(string parts) => AgencyScenarioStore.AddOrUpdate(agency, "ResearchAndDevelopment",
                new ConfigNode("name = ResearchAndDevelopment\nsci = 5\nExpParts\n{\n" + parts + "}\n") { Name = "ResearchAndDevelopment" });

            Load("dummyPart = 0\n");
            Assert.IsFalse(AgencyScenarioStore.GetOrNull(agency, "ResearchAndDevelopment").ToString().Contains("ExpParts"));
            Load("dummyPart = 0\nliquidEngine = 2\nsolidBooster.v2 = 0\n");
            var left = AgencyScenarioStore.GetOrNull(agency, "ResearchAndDevelopment").GetNode("ExpParts").Value.GetAllValues().Single();
            Assert.AreEqual(("liquidEngine", "2"), (left.Key, left.Value));
        }

        private static void Report(Guid agency, string id, string text)
        {
            var milestone = (ShareProgressAchievementsMsgData)Activator.CreateInstance(typeof(ShareProgressAchievementsMsgData), true);
            milestone.Id = id;
            milestone.Data = Encoding.UTF8.GetBytes(text);
            milestone.NumBytes = milestone.Data.Length;
            AgencyScenarioUpdater.WriteAchievement(agency, milestone);
        }

        private static ConfigNode Milestone(Guid agency, params string[] path) => path.Aggregate(
            AgencyScenarioStore.GetOrNull(agency, "ProgressTracking").GetNode("Progress").Value, (node, name) => node?.GetNode(name)?.Value);

        private const string LegacyContracts = "{\nname = ContractSystem\nCONTRACTS\n{\nCONTRACT\n{\nguid = one\nstate = Active\n}\n}\nCONTRACTS_FINISHED\n{\nCONTRACT\n{\nguid = one\nstate = Completed\n}\n}\n}";
        private const string BracedProgress = "{\nname = ProgressTracking\nProgress\n{\nFirstLaunch\n{\ncrew\n{\nitem = Jeb\nitem = Jeb\nitem = Val\n}\n}\n}\n}";

        private void AssertCanonicalContracts()
        {
            var scenario = AgencyScenarioStore.GetOrNull(agency, "ContractSystem");
            Assert.IsNull(scenario.GetNode("CONTRACTS_FINISHED"));
            var contract = scenario.GetNode("CONTRACTS").Value.GetAllNodes().Single();
            Assert.AreEqual("CONTRACT_FINISHED", contract.Name);
            Assert.AreEqual("Completed", contract.GetValue("state").Value);
        }

        private void AssertCrewDeduped()
        {
            var crew = AgencyScenarioStore.GetOrNull(agency, "ProgressTracking")
                .GetNode("Progress").Value.GetNode("FirstLaunch").Value.GetNode("crew").Value;
            CollectionAssert.AreEqual(new[] { "Jeb", "Val" }, crew.GetValues("item").Select(value => value.Value).ToArray());
        }

        [TestMethod]
        public void BracedTechAndScienceAreReadableAndRemainIsolated()
        {
            var tech = Encoding.UTF8.GetBytes("{\nid = basicRocketry\nstate = Available\n}\n");
            Assert.IsTrue(AgencyScenarioUpdater.AppendTechNodeBytes(agency, tech, tech.Length));
            Assert.IsFalse(AgencyScenarioUpdater.AppendTechNodeBytes(agency, tech, tech.Length));
            Assert.IsTrue(AgencyScenarioUpdater.AppendPartPurchase(agency, "basicRocketry", "engine"));
            Assert.IsFalse(AgencyScenarioUpdater.AppendPartPurchase(agency, "basicRocketry", "engine"));
            foreach (var amount in new[] { "0.5", "1.5" })
            {
                var subject = Encoding.UTF8.GetBytes("{\nid = temperature@Kerbin\nsci = " + amount + "\ncap = 2\n}\n");
                AgencyScenarioUpdater.WriteScienceSubject(agency, subject, subject.Length);
            }
            var rd = AgencyScenarioStore.GetOrNull(agency, "ResearchAndDevelopment");
            Assert.AreEqual("engine", rd.GetNodes("Tech").Single().Value.GetValue("part").Value);
            Assert.AreEqual("1.5", rd.GetNodes("Science").Single().Value.GetValue("sci").Value);
            Assert.AreEqual("2", rd.GetNodes("Science").Single().Value.GetValue("cap").Value);
            Assert.AreEqual(0, AgencyScenarioStore.GetOrNull(other, "ResearchAndDevelopment").GetAllNodes().Count);
        }

        [TestMethod]
        public void ContractBatchKeepsLatestStateUnderCanonicalParentAndFiltersOwnership()
        {
            var message = (ShareProgressContractsMsgData)Activator.CreateInstance(typeof(ShareProgressContractsMsgData), true);
            message.Contracts = new[] { Contract(agency, "one", "Active"), Contract(agency, "one", "Completed"), Contract(other, "foreign", "Active") };
            message.ContractCount = message.Contracts.Length;
            AgencyContractStore.WriteContracts(agency, message);
            var scenario = AgencyScenarioStore.GetOrNull(agency, "ContractSystem");
            var children = scenario.GetNode("CONTRACTS").Value.GetAllNodes();
            Assert.AreEqual(1, children.Count);
            Assert.AreEqual("CONTRACT_FINISHED", children.Single().Name);
            Assert.AreEqual("Completed", children.Single().GetValue("state").Value);
            Assert.IsNull(scenario.GetNode("CONTRACTS_FINISHED"));
        }

        [TestMethod]
        public void ForceCompletionUsesCanonicalArchivedContract()
        {
            var message = (ShareProgressContractsMsgData)Activator.CreateInstance(typeof(ShareProgressContractsMsgData), true);
            message.Contracts = new[] { Contract(agency, "one", "Active") };
            message.ContractCount = 1;
            AgencyContractStore.WriteContracts(agency, message);
            Assert.IsTrue(AgencyScenarioUpdater.ForceCompleteContract(agency, "one"));
            var contracts = AgencyScenarioStore.GetOrNull(agency, "ContractSystem").GetNode("CONTRACTS").Value;
            Assert.AreEqual(1, contracts.GetNodes("CONTRACT_FINISHED").Count);
            Assert.AreEqual(0, contracts.GetNodes("CONTRACT").Count);
        }

        private static ContractInfo Contract(Guid owner, string guid, string state)
        {
            var bytes = Encoding.UTF8.GetBytes("{\nguid = " + guid + "\nstate = " + state + "\n}\n");
            return new ContractInfo { OwningAgencyId = owner, Data = bytes, NumBytes = bytes.Length };
        }
    }
}
