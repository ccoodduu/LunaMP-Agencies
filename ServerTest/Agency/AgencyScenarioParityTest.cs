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
            var kerbin = Encoding.UTF8.GetBytes("reached = 6\nOrbit\n{\ncompleted = 20\n}\n");
            var milestone = (ShareProgressAchievementsMsgData)Activator.CreateInstance(typeof(ShareProgressAchievementsMsgData), true);
            milestone.Id = "Kerbin";
            milestone.Data = kerbin;
            milestone.NumBytes = kerbin.Length;

            AgencyScenarioUpdater.WriteAchievement(agency, milestone);

            var own = AgencyScenarioStore.GetOrNull(agency, "ProgressTracking").GetNode("Progress").Value;
            Assert.AreEqual("5", own.GetNode("FirstLaunch").Value.GetValue("completed").Value);
            Assert.AreEqual("20", own.GetNode("Kerbin").Value.GetNode("Orbit").Value.GetValue("completed").Value);
            Assert.AreEqual(before, common.ToString(), "The other agencies did not reach this");
            Assert.IsNull(AgencyScenarioStore.GetOrNull(other, "ProgressTracking"));
        }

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
