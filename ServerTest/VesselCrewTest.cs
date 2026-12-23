using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Settings.Structures;
using Server.System;
using Server.System.Vessel;
using Server.System.Vessel.Classes;
using System;
using System.Linq;

namespace ServerTest
{
    /// <summary>
    /// Who goes outside sends the kerbal, and somebody else flies the vessel. The server hears of both in any order, or only of the first.
    /// </summary>
    [TestClass]
    public class VesselCrewTest
    {
        private static readonly string Tail = string.Concat(new[] { "ORBIT", "ACTIONGROUPS", "DISCOVERY", "FLIGHTPLAN", "CTRLSTATE", "VESSELMODULES" }.Select(n => n + "\n{\n}\n"));
        private readonly Guid _station = Guid.NewGuid();
        private readonly Guid _outside = Guid.NewGuid();

        private bool _modControl;

        [TestInitialize]
        public void Setup()
        {
            _modControl = GeneralSettings.SettingsStore.ModControl;
            GeneralSettings.SettingsStore.ModControl = false;
            VesselStoreSystem.CurrentVessels.Clear();
        }

        [TestCleanup]
        public void Cleanup()
        {
            GeneralSettings.SettingsStore.ModControl = _modControl;
            VesselStoreSystem.CurrentVessels.Clear();
        }

        [TestMethod]
        public void AKerbalThatGoesOutsideIsNotAboardAnyMore()
        {
            Store(_station, Vessel("Station", Part("mk2LanderCabin.v2", 7, "Jeb"), Part("crewCabin", 7, "Bill", "Bob")));
            Store(_outside, Vessel("EVA", Part("kerbalEVA", 7, "Bill")));

            Assert.AreEqual("Jeb, Bob", Crew(_station));
            Assert.AreEqual("Bill", Crew(_outside));
        }

        [TestMethod]
        public void AnOlderCopyOfTheVesselDoesNotTakeTheKerbalBack()
        {
            Store(_outside, Vessel("EVA", Part("kerbalEVA", 7, "Bill")));
            Store(_station, Vessel("Station", Part("crewCabin", 7, "Bill", "Bob")));
            Assert.AreEqual("Bob", Crew(_station));

            VesselStoreSystem.CurrentVessels.TryRemove(_outside, out _);
            Store(_station, Vessel("Station", Part("crewCabin", 7, "Bill", "Bob")));
            Assert.AreEqual("Bill, Bob", Crew(_station), "who boards leaves no kerbal outside");
        }

        [TestMethod]
        public void AKerbalWithTheSameNameInAnotherAgencyStaysAboard()
        {
            var other = Guid.NewGuid();
            Store(_station, Vessel("Station", Part("crewCabin", 7, "Bill")));
            Store(other, Vessel("Station", Part("crewCabin", 8, "Bill")));
            Store(_outside, Vessel("EVA", Part("kerbalEVA", 7, "Bill")));

            Assert.AreEqual("", Crew(_station));
            Assert.AreEqual("Bill", Crew(other));
        }

        [TestMethod]
        public void AKerbalInACommandSeatIsAPartOfTheVessel()
        {
            Store(_outside, Vessel("EVA", Part("kerbalEVAfemale", 7, "Val")));
            Store(_station, Vessel("Rover", Part("seatExternalCmd", 7), Part("kerbalEVAfemale", 7, "Val")));

            Assert.AreEqual("Val", Crew(_station));
        }

        private static void Store(Guid id, string text) => VesselDataUpdater.RawConfigNodeInsertOrUpdate(id, text, !VesselStoreSystem.VesselExists(id)).Wait();

        private static string Crew(Guid id) => string.Join(", ", VesselStoreSystem.CurrentVessels[id].Parts.GetAllValues()
            .SelectMany(p => p.Fields.GetAll()).Where(f => f.Key == "crew").Select(f => f.Value));

        private static string Vessel(string type, params string[] parts) => $"type = {type}\n{string.Concat(parts)}{Tail}";

        private static int _uid;

        private static string Part(string name, int mission, params string[] crew) =>
            $"PART\n{{\nname = {name}\nuid = {++_uid}\nmid = {mission}\n{string.Concat(crew.Select(c => $"crew = {c}\n"))}}}\n";
    }
}
