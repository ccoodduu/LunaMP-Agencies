using LmpCommon.Locks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Agency;
using Server.Settings.Structures;
using Server.System;
using Server.System.Vessel;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace ServerTest.Agency
{
    /// <summary>
    /// The server decides who is in no vessel any more, because a client may miss a vessel. A wrong answer puts a kerbal into two vessels, or
    /// keeps it out of all flights for ever.
    /// </summary>
    [TestClass]
    [DoNotParallelize]
    public class LostCrewTest
    {
        private AgencyTestScope _scope;
        [TestInitialize]
        public void Setup() => _scope = new AgencyTestScope();
        [TestCleanup]
        public void Cleanup() => _scope.Dispose();

        [TestMethod]
        public void OnlyWhoIsInNoVesselComesHome()
        {
            Directory.CreateDirectory(KerbalSystem.KerbalsPath);
            string File(string name) => Path.Combine(KerbalSystem.KerbalsPath, name + ".txt");
            foreach (var name in new[] { "Aboard", "Lost", "Launching", "Other" }) Write(File(name), name, "Assigned");
            Write(File("Dead"), "Dead", "Dead");
            VesselStoreSystem.CurrentVessels[Guid.NewGuid()] = CommonAgencyTest.Craft("Aboard");
            var held = new LockDefinition(LockType.Kerbal, "Pilot", "Launching");
            LockSystem.AcquireLock(held, true, out _);

            KerbalSystem.BringLostCrewHome(new[] { "Aboard", "Lost", "Launching", "Dead" });
            LockSystem.ReleaseLock(held);
            Assert.AreEqual("Available", State(File("Lost")));
            Assert.AreEqual("Assigned", State(File("Aboard")));
            Assert.AreEqual("Assigned", State(File("Launching")), "The vessel of a launch comes after the crew");
            Assert.AreEqual("Dead", State(File("Dead")));
            Assert.AreEqual("Assigned", State(File("Other")), "Nobody asked for this one");

            KerbalSystem.BringLostCrewHome();
            Assert.AreEqual("Available", State(File("Other")));
            Assert.AreEqual("Assigned", State(File("Aboard")));
        }

        [TestMethod]
        public void AVesselThatWaitsToBeStoredKeepsItsCrew()
        {
            var file = Path.Combine(KerbalSystem.KerbalsPath, "Launched.txt");
            Directory.CreateDirectory(KerbalSystem.KerbalsPath);
            Write(file, "Launched", "Assigned");
            var craft = Guid.NewGuid();

            Task looking;
            lock (AgencyVesselMap.TransactionGate) // a busy server
            {
                VesselDataUpdater.RawConfigNodeInsertOrUpdate(craft, CommonAgencyTest.Craft("Launched").ToString(), true);
                looking = KerbalSystem.BringLostCrewHomeAsync("Pilot", new[] { "Launched" });
                Assert.IsFalse(looking.Wait(200));
            }
            Assert.IsTrue(looking.Wait(5000));
            Assert.IsTrue(VesselStoreSystem.VesselExists(craft));
            Assert.AreEqual("Assigned", State(file));
        }

        [TestMethod]
        public void EachAgencyHasItsOwnRoster()
        {
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = true;
            var agency = AgencySystem.EnsureSoloAgency("ann", "Ann");
            Write(AgencyKerbalStore.KerbalPath(agency.Id, "Lost"), "Lost", "Assigned");
            KerbalSystem.BringLostCrewHome();
            Assert.AreEqual("Available", State(AgencyKerbalStore.KerbalPath(agency.Id, "Lost")));
        }

        /// <summary>
        /// Bob docked to the station of Ann, so he sits in a craft of hers. His game does not report what she does with it, hers does.
        /// </summary>
        [TestMethod]
        public void TheOwnerLearnsWhatAnotherAgencyDidWithAKerbal()
        {
            GeneralSettings.SettingsStore.AgencyKerbalsPerAgency = true;
            var bob = AgencySystem.EnsureSoloAgency("bob", "Bob");
            var file = AgencyKerbalStore.KerbalPath(bob.Id, "Guest");
            File.WriteAllText(file, "name = Guest\ntype = Tourist\nstate = Assigned\nextraXP = 0\n");
            const string report = "name = Guest\ntype = Unowned\nstate = Dead\nextraXP = 7\n";

            Assert.IsTrue(AgencyKerbalStore.TakeReport("Guest", report, out var owner, out var text));
            Assert.AreEqual(bob.Id, owner);
            Assert.AreEqual("name = Guest\ntype = Tourist\nstate = Dead\nextraXP = 7\n", text);
            Assert.AreEqual(text, File.ReadAllText(file));
            Assert.IsFalse(AgencyKerbalStore.TakeReport("Guest", report.Replace("Dead", "Available"), out _, out _), "Nobody comes back from the dead");
        }

        [TestMethod]
        public void AnUnreadableFileDoesNotStopTheOthers()
        {
            Directory.CreateDirectory(KerbalSystem.KerbalsPath);
            foreach (var name in new[] { "First", "Second", "Third" }) Write(Path.Combine(KerbalSystem.KerbalsPath, name + ".txt"), name, "Assigned");
            using (File.Open(Path.Combine(KerbalSystem.KerbalsPath, "Second.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                KerbalSystem.BringLostCrewHome();
            CollectionAssert.AreEqual(new[] { "Available", "Assigned", "Available" }, new[] { "First", "Second", "Third" }
                .Select(name => State(Path.Combine(KerbalSystem.KerbalsPath, name + ".txt"))).ToArray());
        }

        private static void Write(string file, string name, string state) => File.WriteAllText(file, $"name = {name}\ntype = Crew\nstate = {state}\nidx = 0\n");

        private static string State(string file) => File.ReadAllText(file).Split("state = ")[1].Split('\n')[0];
    }
}
