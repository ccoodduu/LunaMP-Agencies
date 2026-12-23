using LmpCommon.Agency;
using LmpCommon.Logbook;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Context;
using Server.Settings.Structures;
using Server.System;
using System;
using System.IO;
using System.Linq;

namespace ServerTest
{
    /// <summary>
    /// What the server writes into the mission log, and that it is still there after a restart.
    /// </summary>
    [TestClass]
    public class MissionLogTest
    {
        private static readonly DateTime Noon = new DateTime(2026, 1, 1, 12, 0, 0);
        private string _universe;

        [TestInitialize]
        public void Setup()
        {
            _universe = ServerContext.UniverseDirectory;
            ServerContext.UniverseDirectory = Path.Combine(Path.GetTempPath(), "MissionLogTest" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(ServerContext.UniverseDirectory);
            MissionLogSystem.Load();
        }

        [TestCleanup]
        public void Cleanup()
        {
            Directory.Delete(ServerContext.UniverseDirectory, true);
            ServerContext.UniverseDirectory = _universe;
            GeneralSettings.SettingsStore.AgencyHideCraft = false;
            MissionLogSystem.Load();
        }

        private static MissionLogEntry Landing(string body) => new MissionLogEntry { Kind = MissionLogKind.Landing, Player = "Bob", Subject = "Eagle", Body = body };

        private static MissionLogKind?[] Flight(string type, string body, params (int Second, string Situation)[] steps)
        {
            var vessel = Guid.NewGuid();
            return steps.Select(s => MissionWatcher.Change(vessel, type, s.Situation, body, Noon.AddSeconds(s.Second))).Where(k => k != null).ToArray();
        }

        [TestMethod]
        public void ALaunchIsWrittenOnceAndOnlyWhenTheVesselLeavesThePad()
        {
            CollectionAssert.AreEqual(new MissionLogKind?[] { MissionLogKind.Launch },
                Flight("Ship", "Kerbin", (0, "PRELAUNCH"), (5, "PRELAUNCH"), (10, "FLYING"), (60, "SUB_ORBITAL"), (300, "ORBITING")));
            CollectionAssert.AreEqual(new MissionLogKind?[] { MissionLogKind.Launch }, Flight("Rover", "Kerbin", (0, "PRELAUNCH"), (5, "LANDED")));
            Assert.AreEqual(0, Flight("Ship", "Kerbin", (0, "FLYING"), (5, "SUB_ORBITAL")).Length, "a vessel that was already flying when the server started");
        }

        [TestMethod]
        public void ALandingOnAnotherBodyCountsButNotABounce()
        {
            CollectionAssert.AreEqual(new MissionLogKind?[] { MissionLogKind.Landing, MissionLogKind.Landing },
                Flight("Lander", "Mun", (0, "ORBITING"), (100, "SUB_ORBITAL"), (200, "LANDED"), (201, "SUB_ORBITAL"), (203, "LANDED"),
                    (500, "SUB_ORBITAL"), (600, "LANDED")));
            Assert.AreEqual(1, Flight("Ship", "Laythe", (0, "FLYING"), (100, "SPLASHED"), (110, "LANDED")).Length, "from the water to the beach is one landing");
        }

        [TestMethod]
        public void KerbinDebrisAndKerbalsOnFootAreNoLandings()
        {
            Assert.AreEqual(0, Flight("Ship", "Kerbin", (0, "FLYING"), (100, "LANDED")).Length);
            Assert.AreEqual(0, Flight("Debris", "Mun", (0, "SUB_ORBITAL"), (100, "LANDED")).Length);
            Assert.AreEqual(0, Flight("EVA", "Mun", (0, "SUB_ORBITAL"), (100, "LANDED")).Length);
        }

        [TestMethod]
        public void OnlyTheFirstLandingOnABodyIsTheFirstAlsoAfterARestart()
        {
            MissionLogSystem.Add(Landing("Mun"));
            MissionLogSystem.Save();
            MissionLogSystem.Load();
            MissionLogSystem.Add(Landing("Mun"));
            MissionLogSystem.Add(Landing("Minmus"));
            CollectionAssert.AreEqual(new[] { true, false, true }, MissionLogSystem.Latest(10).Select(e => e.First).ToArray());
            Assert.AreEqual("Bob landed Eagle on Mun, the first landing there", MissionLogSystem.Latest(10)[0].Describe(new MissionLogText()));
        }

        [TestMethod]
        public void ARecordIsWrittenOncePerStepAndOnlyForAPilot()
        {
            MissionLogEntry Create(MissionLogKind kind, int step) => new MissionLogEntry { Kind = kind, Value = step };
            MissionLogSystem.AddRecord(9000, 300, Create);
            MissionLogSystem.AddRecord(12000, 300, (kind, step) => null);
            MissionLogSystem.AddRecord(12000, 400, Create);
            MissionLogSystem.AddRecord(13000, 500, Create);
            MissionLogSystem.AddRecord(300000, 2300, Create);
            MissionLogSystem.AddRecord(double.NaN, double.NaN, Create);
            MissionLogSystem.AddRecord(0, 1e9, Create);
            CollectionAssert.AreEqual(new[] { (MissionLogKind.Height, 10), (MissionLogKind.Speed, 340), (MissionLogKind.Height, 250), (MissionLogKind.Speed, 2200) },
                MissionLogSystem.Latest(10).Select(e => (e.Kind, e.Value)).ToArray());
        }

        [TestMethod]
        public void TheLogKeepsTheLastEntriesAndADamagedFileIsPutAside()
        {
            for (var i = 0; i < MissionLogSystem.MaxEntries + 5; i++) MissionLogSystem.Add(new MissionLogEntry { Kind = MissionLogKind.Launch, Time = i });
            Assert.AreEqual(5, MissionLogSystem.Latest(int.MaxValue).First().Time);
            Assert.AreEqual(1004, MissionLogSystem.Latest(1).Single().Time);

            var file = Path.Combine(ServerContext.UniverseDirectory, "MissionLog.json");
            File.WriteAllText(file, "{\"Entries\": [");
            MissionLogSystem.Load();
            Assert.AreEqual(0, MissionLogSystem.Latest(10).Length);
            Assert.IsTrue(File.Exists(file + ".broken"));
        }

        [TestMethod]
        public void WhereCraftAreHiddenAPlayerReadsOnlyTheOwnAgencysEntries()
        {
            Guid mine = Guid.NewGuid(), theirs = Guid.NewGuid();
            MissionLogSystem.Add(new MissionLogEntry { Agency = mine, Subject = "mine" });
            MissionLogSystem.Add(new MissionLogEntry { Agency = theirs, Subject = "theirs" });
            Assert.AreEqual(2, MissionLogSystem.Latest(10, mine).Length);
            GeneralSettings.SettingsStore.AgencyHideCraft = true;
            Assert.AreEqual("mine", MissionLogSystem.Latest(10, mine).Single().Subject);
            Assert.AreEqual(2, MissionLogSystem.Latest(10).Length, "the host");
        }
    }
}
