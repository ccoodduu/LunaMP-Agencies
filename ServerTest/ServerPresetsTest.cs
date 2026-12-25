using LmpCommon.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Agency;
using Server.Command.Command;
using Server.Settings;
using Server.Settings.Definition;
using Server.Settings.Structures;
using ServerTest.Agency;
using System.IO;
using System.Linq;

namespace ServerTest
{
    [TestClass]
    [DoNotParallelize]
    public class ServerPresetsTest
    {
        private AgencyTestScope _scope;

        [TestInitialize]
        public void Setup() => _scope = new AgencyTestScope();

        [TestCleanup]
        public void Cleanup() => _scope.Dispose();

        [TestMethod]
        public void APresetWritesOnlyItsOwnSettings()
        {
            string[] own =
            {
                nameof(GeneralSettingsDefinition.GameMode), nameof(GeneralSettingsDefinition.AgencyForNewPlayers),
                nameof(GeneralSettingsDefinition.AgencyKerbalsPerAgency), nameof(GeneralSettingsDefinition.AgencyLaunchSitesPerAgency),
                nameof(GeneralSettingsDefinition.AgencyClaimLaunchSites), nameof(GeneralSettingsDefinition.AgencyVesselOwnership),
                nameof(GeneralSettingsDefinition.AgencyTrade), nameof(GeneralSettingsDefinition.AgencyContractsPoolPerAgency),
                nameof(GeneralSettingsDefinition.AgencyExperimentsPerAgency), nameof(GeneralSettingsDefinition.AgencyCommNetPerAgency),
                nameof(GeneralSettingsDefinition.AgencyCommNetOptIn), nameof(GeneralSettingsDefinition.AgencyHideCraft),
            };
            var settings = new GeneralSettings();
            settings.Edit(s =>
            {
                foreach (var property in typeof(GeneralSettingsDefinition).GetProperties())
                {
                    if (property.PropertyType == typeof(string)) property.SetValue(s, "host");
                    if (property.PropertyType == typeof(int)) property.SetValue(s, 7);
                    if (property.PropertyType == typeof(bool)) property.SetValue(s, !(bool)property.GetValue(s));
                }
            });
            var before = settings.Read();
            foreach (var preset in ServerPresets.Names)
            {
                ServerPresets.Apply(preset);
                Assert.IsTrue(settings.Read().AgencyContractsPoolPerAgency, "A player outside the agency could hold the only contract lock");
                foreach (var property in typeof(GeneralSettingsDefinition).GetProperties().Where(p => !own.Contains(p.Name)))
                    Assert.AreEqual(property.GetValue(before), property.GetValue(settings.Read()), $"{preset} changed {property.Name}");
            }
        }

        [TestMethod]
        public void GoingFromTheSharedBaseToSeparateBasesAndBackChangesTheFileOnly()
        {
            var settings = new GeneralSettings();
            Assert.IsTrue(new PresetCommand().Execute("SharedBase"));
            Assert.AreEqual(ServerPresets.SharedBaseAgency, settings.Read().AgencyForNewPlayers);
            Assert.AreEqual(GameMode.Career, settings.Read().GameMode);
            Assert.AreEqual(0, ServerPresets.Apply("sharedbase"), "The second time there is nothing to change");

            Assert.IsTrue(new PresetCommand().Execute(" bases "));
            Assert.AreEqual("", settings.Read().AgencyForNewPlayers);
            Assert.IsTrue(settings.Read().AgencyVesselOwnership);
            Assert.IsFalse(settings.Read().AgencyLaunchSitesPerAgency, "Everybody uses the same launch pad");
            Assert.IsFalse(settings.Read().AgencyHideCraft);
            Assert.IsTrue(settings.Read().AgencyExperimentsPerAgency, "A place where another group was still brings science");
            Assert.IsFalse(GeneralSettings.SettingsStore.AgencyVesselOwnership, "The running server keeps its settings until the restart");

            Assert.IsTrue(new PresetCommand().Execute("sharedbase"));
            Assert.IsFalse(settings.Read().AgencyVesselOwnership);
        }

        [TestMethod]
        public void TheSharedBaseKeepsTheHostsNameForIt()
        {
            new GeneralSettings().Edit(s => s.AgencyForNewPlayers = "Our Base");
            ServerPresets.Apply("sharedbase");
            Assert.AreEqual("Our Base", new GeneralSettings().Read().AgencyForNewPlayers);
        }

        [TestMethod]
        public void AnUnknownPresetOrAnUnreadableFileChangesNothing()
        {
            var settings = new GeneralSettings();
            Assert.IsFalse(new PresetCommand().Execute("coop"));
            Assert.IsFalse(File.Exists(settings.SettingsPath));

            File.WriteAllText(settings.SettingsPath, "<broken");
            Assert.ThrowsException<System.Exception>(() => ServerPresets.Apply("bases"));
            Assert.AreEqual("<broken", File.ReadAllText(settings.SettingsPath));
        }
    }
}
