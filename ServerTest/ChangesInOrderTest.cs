using LmpCommon.Message;
using LmpCommon.Enums;
using LmpCommon.Message.Data.ShareProgress;
using LmpCommon.Message.Data.Vessel;
using LunaConfigNode.CfgNode;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Settings.Structures;
using Server.System;
using Server.System.Scenario;
using Server.System.Vessel;
using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ServerTest
{
    /// <summary>
    /// Two changes of the same thing right after each other: whoever joins later has to see the last one. Not every round showed the mistake.
    /// </summary>
    [TestClass, DoNotParallelize]
    public class ChangesInOrderTest
    {
        private const int Rounds = 1000;
        private static readonly ClientMessageFactory Factory = new ClientMessageFactory();
        private readonly Guid _vessel = Guid.NewGuid();
        private bool _modControl;

        [TestInitialize]
        public void Setup()
        {
            _modControl = GeneralSettings.SettingsStore.ModControl;
            GeneralSettings.SettingsStore.ModControl = false;
            VesselStoreSystem.CurrentVessels.Clear();
            ScenarioStoreSystem.CurrentScenarios.Clear();
        }

        [TestCleanup]
        public void Cleanup()
        {
            GeneralSettings.SettingsStore.ModControl = _modControl;
            VesselStoreSystem.CurrentVessels.Clear();
            ScenarioStoreSystem.CurrentScenarios.Clear();
        }

        [TestMethod]
        public void TheLastActionGroupOfAVesselWins()
        {
            StoreVessel(false);
            Assert.AreEqual(0, Wrong(last =>
            {
                Switch(!last);
                Switch(last);
                VesselDataUpdater.WaitForChanges(_vessel);
                return Light();
            }));
        }

        [TestMethod]
        public void TheLastFieldOfAPartWins()
        {
            StoreVessel(false);
            Assert.AreEqual(0, Wrong(last =>
            {
                Deploy(!last);
                Deploy(last);
                VesselDataUpdater.WaitForChanges(_vessel);
                return VesselStoreSystem.CurrentVessels[_vessel].GetPart(7).GetSingleModule("ModuleTest").GetValue("deployed").Value;
            }));
        }

        [TestMethod]
        public void AChangeAfterADefinitionIsNotLostAndTheLastDefinitionWins()
        {
            StoreVessel(false);
            Assert.AreEqual(0, Wrong(last =>
            {
                StoreVessel(!last);
                Switch(last);
                VesselDataUpdater.WaitForChanges(_vessel);
                return Light();
            }), "changed after the definition");
            Assert.AreEqual(0, Wrong(last =>
            {
                Switch(!last);
                StoreVessel(!last);
                StoreVessel(last);
                VesselDataUpdater.WaitForChanges(_vessel);
                return Light();
            }), "a newer definition");
        }

        [TestMethod]
        public void TheLastStateOfAScenarioWins()
        {
            ScenarioStoreSystem.CurrentScenarios["ScenarioDestructibles"] = new ConfigNode("Pad\n{\nintact = True\n}\n");
            Assert.AreEqual(0, Wrong(last =>
            {
                ScenarioDataUpdater.WriteRepairedDestroyedDataToFile("Pad", !last);
                ScenarioDataUpdater.WriteRepairedDestroyedDataToFile("Pad", last);
                ScenarioDataUpdater.WaitForChanges("ScenarioDestructibles");
                return ScenarioStoreSystem.CurrentScenarios["ScenarioDestructibles"].GetNode("Pad").Value.GetValue("intact").Value;
            }), "a building");

            ScenarioStoreSystem.CurrentScenarios["ResearchAndDevelopment"] = new ConfigNode("sci = 0\n");
            Assert.AreEqual(0, Wrong(last =>
            {
                StoreScience(!last);
                StoreScience(last);
                ScenarioDataUpdater.WaitForChanges("ResearchAndDevelopment");
                return ScenarioStoreSystem.CurrentScenarios["ResearchAndDevelopment"].GetNodes("Science").Single().Value.GetValue("title").Value;
            }), "an experiment");

            Assert.AreEqual(0, Wrong(last =>
            {
                ScenarioDataUpdater.RawConfigNodeInsertOrUpdate("Test", $"value = {!last}\n");
                ScenarioDataUpdater.RawConfigNodeInsertOrUpdate("Test", $"value = {last}\n");
                ScenarioDataUpdater.WaitForChanges("Test");
                return ScenarioStoreSystem.CurrentScenarios["Test"].GetValue("value").Value;
            }), "a whole scenario");
        }

        [TestMethod]
        public void ABackupCanWaitForTheLastChangesOfAllVesselsButNotForEver()
        {
            var goOn = new ManualResetEventSlim();
            var stored = 0;
            var changes = new ChangesInOrder<int>("a test");
            for (var i = 0; i < 100; i++)
                changes.Add(i, () =>
                {
                    goOn.Wait();
                    Interlocked.Increment(ref stored);
                });

            Assert.IsFalse(changes.WaitForAll(TimeSpan.FromMilliseconds(100)));
            goOn.Set();
            Assert.IsTrue(changes.WaitForAll(TimeSpan.FromSeconds(10)));
            Assert.AreEqual(100, stored);
        }

        [TestMethod]
        public async Task ADefinitionThatFailsIsToldAndTheNextOneIsStored()
        {
            var fails = VesselDataUpdater.RawConfigNodeInsertOrUpdate(_vessel, null, true);
            StoreVessel(true);
            VesselDataUpdater.WaitForChanges(_vessel);
            Assert.AreEqual("True", Light());
            await Assert.ThrowsExceptionAsync<ArgumentNullException>(() => fails);
        }

        /// <summary>In how many rounds the stored value is not the last one</summary>
        private static int Wrong(Func<bool, string> stored) => Enumerable.Range(0, Rounds).Select(i => i % 2 == 0).Count(last => stored(last) != last.ToString());

        private void Switch(bool on)
        {
            var change = Factory.CreateNewMessageData<VesselActionGroupMsgData>();
            change.VesselId = _vessel;
            change.ActionGroupString = "Light";
            change.Value = on;
            VesselDataUpdater.WriteActionGroupDataToFile(change);
        }

        private void Deploy(bool deployed)
        {
            var change = Factory.CreateNewMessageData<VesselPartSyncFieldMsgData>();
            change.VesselId = _vessel;
            change.PartFlightId = 7;
            change.ModuleName = "ModuleTest";
            change.FieldName = "deployed";
            change.FieldType = PartSyncFieldType.Boolean;
            change.BoolValue = deployed;
            VesselDataUpdater.WritePartSyncFieldDataToFile(change);
        }

        private static void StoreScience(bool value)
        {
            var data = Encoding.UTF8.GetBytes($"id = test@KerbinSrfLanded\ntitle = {value}\n");
            ScenarioDataUpdater.WriteScienceSubjectDataToFile(new ScienceSubjectInfo { Id = "test@KerbinSrfLanded", Data = data, NumBytes = data.Length });
        }

        private string Light() => VesselStoreSystem.CurrentVessels[_vessel].ActionGroups.GetSingle("Light").Value;

        private void StoreVessel(bool light)
        {
            VesselDataUpdater.RawConfigNodeInsertOrUpdate(_vessel, "type = Ship\nPART\n{\nname = test\nuid = 7\nMODULE\n{\nname = ModuleTest\ndeployed = False\n}\n}\n" +
                $"ORBIT\n{{\n}}\nACTIONGROUPS\n{{\nLight = {light}\n}}\n" + string.Concat(new[] { "DISCOVERY", "FLIGHTPLAN", "CTRLSTATE", "VESSELMODULES" }.Select(n => n + "\n{\n}\n")),
                !VesselStoreSystem.VesselExists(_vessel));
            if (!VesselStoreSystem.VesselExists(_vessel)) VesselDataUpdater.WaitForChanges(_vessel);
        }
    }
}
