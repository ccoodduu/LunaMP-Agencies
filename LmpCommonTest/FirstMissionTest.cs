using LmpCommon.Missions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommonTest
{
    /// <summary>
    /// Which flights tick off which steps of the first missions.
    /// </summary>
    [TestClass]
    public class FirstMissionTest
    {
        private static readonly string[] Both = { "Ann", "Bob" };
        private static readonly string[] Ann = { "Ann" };

        /// <summary>
        /// One agency, whose flights the test tells as the server would.
        /// </summary>
        private class Agency
        {
            private readonly FlightWatch _watch = new FlightWatch();
            private DateTime _now = new DateTime(2026, 12, 24);
            private readonly Dictionary<string, Guid> _vessels = new Dictionary<string, Guid>();
            public MissionBook Book { get; } = new MissionBook();

            /// <summary>
            /// "Mission.step", in the order of the list, for what is new after this news
            /// </summary>
            public string Hears(string vessel, string situation, string body = "Kerbin", double height = 0, string[] players = null, string crew = "Jeb Bill", string type = "Ship",
                double speed = 0, uint launch = 1, Deed deeds = Deed.None)
            {
                _now = _now.AddSeconds(1.5);
                if (!_vessels.ContainsKey(vessel)) _vessels[vessel] = Guid.NewGuid();
                var news = new FlightNews
                {
                    Vessel = _vessels[vessel], Type = type, Situation = situation, Body = body, Height = height, Speed = speed, Players = players ?? Both, Pilot = (players ?? Both)[0],
                    Crew = crew.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToDictionary(k => k, _ => launch)
                };
                var ticks = new List<MissionTick>();
                foreach (var seen in _watch.See(news, _now))
                    if (ReferenceEquals(seen.Players, news.Players)) deeds |= seen.Deeds;
                    else ticks.AddRange(Book.Tick(seen.Deeds, Deed.None, seen.Players, 1));
                ticks.AddRange(Book.Fly(news, deeds, 1));
                return string.Join(", ", ticks.OrderBy(t => t.Mission).ThenBy(t => t.Step).Select(t => $"{t.Mission}.{t.Step + 1}"));
            }

            public void Waits(double seconds) => _now = _now.AddSeconds(seconds);
        }

        [TestMethod]
        public void AFlightCountsForEveryMissionThatItFits()
        {
            var agency = new Agency();
            Assert.AreEqual("", agency.Hears("Swift", "PRELAUNCH"));
            Assert.AreEqual("Hop.1", agency.Hears("Swift", "FLYING"));
            Assert.AreEqual("Hop.2", agency.Hears("Swift", "FLYING", height: 6000));
            Assert.AreEqual("Space.1", agency.Hears("Swift", "SUB_ORBITAL", height: 30000));
            Assert.AreEqual("Space.2", agency.Hears("Swift", "SUB_ORBITAL", height: 70001));
            Assert.AreEqual("Orbit.1", agency.Hears("Swift", "ORBITING", height: 80000));
            Assert.AreEqual("", agency.Hears("Swift", "FLYING", height: 9000));
            Assert.AreEqual("Hop.3, Space.3, Orbit.2", agency.Hears("Swift", "SPLASHED"));
            Assert.AreEqual("", agency.Hears("Swift", "SPLASHED"));
        }

        [TestMethod]
        public void APlayerAloneOnlyDoesWhatNeedsNobodyElse()
        {
            var agency = new Agency();
            agency.Hears("Swift", "PRELAUNCH", players: Ann);
            Assert.AreEqual("Hop.2, Space.1", agency.Hears("Swift", "ORBITING", height: 80000, players: Ann));
            Assert.AreEqual("Space.2, Orbit.1", agency.Hears("Swift", "ORBITING", height: 80000), "the friend comes aboard in orbit");
            Assert.AreEqual("", agency.Hears("Probe", "ORBITING", height: 80000, crew: ""), "nobody is aboard");
        }

        [TestMethod]
        public void HomeCountsForWhoWasThereAlsoWithoutTheShip()
        {
            var agency = new Agency();
            agency.Hears("Skylark", "SUB_ORBITAL", height: 71000);
            Assert.AreEqual("", agency.Hears("Rover", "LANDED", crew: "Val"), "another kerbal at home");
            Assert.AreEqual("", agency.Hears("Skylark", "LANDED", "Mun", crew: "Val", players: Ann));
            Assert.AreEqual("Hop.3, Space.3", agency.Hears("Bill on a parachute", "LANDED", crew: "Bill", type: "EVA", players: new[] { "Bob" }));
            Assert.AreEqual("", agency.Hears("Skylark", "LANDED"), "it counts once");
            Assert.AreEqual(0, agency.Book.Kerbals.Count, "who is home begins again");
        }

        [TestMethod]
        public void WhatAKerbalDidBeforeTheLaunchDoesNotCount()
        {
            var agency = new Agency();
            agency.Hears("Skylark", "SUB_ORBITAL", height: 71000, players: Ann);
            // It died and came back to the astronaut complex, so nobody heard of a landing.
            agency.Hears("Flea", "PRELAUNCH", players: Ann);
            Assert.AreEqual("", agency.Hears("Flea", "LANDED", players: Ann));
        }

        [TestMethod]
        public void AKerbalGoesOutsideAndGetsInAgain()
        {
            var agency = new Agency();
            agency.Hears("Swift", "ORBITING", height: 80000);
            Assert.AreEqual("SpaceWalk.1", agency.Hears("Bill", "ORBITING", height: 80000, crew: "Bill", type: "EVA", players: new[] { "Bob" }));
            Assert.AreEqual("", agency.Hears("Swift", "ORBITING", height: 80000, crew: "Jeb"));
            Assert.AreEqual("SpaceWalk.2", agency.Hears("Swift", "ORBITING", height: 80000));
            Assert.AreEqual("Hop.3, Space.3, Orbit.2", agency.Hears("Swift", "LANDED", crew: "Jeb"), "the one who did not go outside");
            Assert.AreEqual("SpaceWalk.3", agency.Hears("Rescue", "LANDED", crew: "Bill"));
        }

        [TestMethod]
        public void TwoShipsDockAndAKerbalChangesOver()
        {
            var agency = new Agency();
            string Orbits(string ship, string player, string crew, uint launch, Deed deeds = Deed.None, string type = "Ship") =>
                agency.Hears(ship, "ORBITING", height: 100000, players: new[] { player }, crew: crew, launch: launch, deeds: deeds, type: type);

            Orbits("One", "Ann", "Jeb", 1);
            agency.Waits(20);
            Assert.AreEqual("", Orbits("Two", "Bob", "Bill", 2), "Ann's ship was there long ago");
            Assert.AreEqual("Docking.1", Orbits("One", "Ann", "Jeb", 1));
            Assert.AreEqual("Docking.2", Orbits("One", "Ann", "Jeb", 1, Deed.Dock));
            Orbits("Two", "Bob", "Bill", 2, Deed.Dock);
            Assert.AreEqual("", Orbits("Both", "Ann", "Jeb", 1));
            Assert.AreEqual("Docking.3", Orbits("Both", "Ann", "Jeb Bill", 1), "Bill sits in the ship of the first launch now");
            Assert.AreEqual("Station.1, Station.2", Orbits("Both", "Ann", "Jeb Bill", 1, Deed.DockToStation, "Station"));
            Assert.AreEqual("Hop.3, Docking.4", agency.Hears("One", "SPLASHED", crew: "Bill", players: Ann));
        }

        [TestMethod]
        public void WhoIsLostHasDoneNothing()
        {
            var agency = new Agency();
            agency.Hears("Swift", "PRELAUNCH");
            agency.Hears("Swift", "SUB_ORBITAL", height: 80000);
            agency.Book.Lose(new[] { "Jeb" });
            Assert.AreEqual("", agency.Hears("Jeb", "LANDED", crew: "Jeb", type: "EVA", players: Ann), "KSP brought him back, and he walks around");
            Assert.AreEqual("Hop.3, Space.3", agency.Hears("Bill", "LANDED", crew: "Bill", type: "EVA", players: Ann), "Bill came home");
        }

        [TestMethod]
        public void OnlyARoverIsDriven()
        {
            var agency = new Agency();
            Assert.AreEqual("", agency.Hears("Pod", "LANDED", speed: 6), "a pod that touches the ground");
            Assert.AreEqual("Walk.2", agency.Hears("Rover", "LANDED", speed: 6, type: "Rover"));
        }

        [TestMethod]
        public void TheWayToTheMunAndBack()
        {
            var agency = new Agency();
            Assert.AreEqual("Hop.2, Space.1, Space.2, Mun.1", agency.Hears("Crane", "ESCAPING", "Mun", 2000000));
            Assert.AreEqual("Mun.2", agency.Hears("Crane", "ORBITING", "Mun", 20000));
            Assert.AreEqual("MunLanding.1", agency.Hears("Crane", "LANDED", "Mun"));
            Assert.AreEqual("MunLanding.2", agency.Hears("Bill", "LANDED", "Mun", crew: "Bill", type: "EVA", players: new[] { "Bob" }));
            Assert.AreEqual("", agency.Hears("Bill", "SUB_ORBITAL", "Mun", 3, crew: "Bill", type: "EVA", players: new[] { "Bob" }), "a jump on the Mun is no walk in space");
            Assert.AreEqual("Hop.3, Space.3, Mun.3, MunLanding.4", agency.Hears("Crane", "LANDED"));
        }

        [TestMethod]
        public void BothWalkAndDriveAtTheSpaceCenter()
        {
            var agency = new Agency();
            string Walks(string player, string kerbal) => agency.Hears(kerbal, "LANDED", crew: kerbal, type: "EVA", players: new[] { player });
            Assert.AreEqual("", Walks("Ann", "Jeb"));
            Assert.AreEqual("Walk.1", Walks("Bob", "Bill"));
            Assert.AreEqual("", agency.Hears("Rover", "LANDED", type: "Rover", speed: 1));
            Assert.AreEqual("", agency.Hears("Rover", "LANDED", type: "Rover", speed: 8, players: Ann));
            Assert.AreEqual("Walk.2", agency.Hears("Rover", "LANDED", type: "Rover", speed: 8));
        }

        [TestMethod]
        public void AStepCanBeTickedByHand()
        {
            var book = new MissionBook();
            Assert.IsTrue(book.Set(MissionId.Orbit, 1, true, "Ann", 5));
            Assert.IsFalse(book.Set(MissionId.Orbit, 1, true, "Bob", 6));
            Assert.IsFalse(book.Set(MissionId.Orbit, 2, true, "Ann", 6), "there is no such step");
            Assert.IsFalse(book.Set((MissionId)99, 0, true, "Ann", 6));
            Assert.AreEqual("Orbit 1 Ann 5", string.Join(", ", book.Ticks().Select(t => $"{t.Mission} {t.Step} {t.Players} {t.Time}")));
            Assert.IsTrue(book.Set(MissionId.Orbit, 1, false, "Bob", 7));
            Assert.AreEqual(0, book.Ticks().Length);
        }

        /// <summary>
        /// The file names them, and two with one name would tick each other off.
        /// </summary>
        [TestMethod]
        public void EveryStepOfAMissionHasItsOwnName()
        {
            foreach (var mission in FirstMission.All) Assert.AreEqual(mission.Steps.Length, mission.Steps.Select(s => s.Deed).Distinct().Count(), mission.Id.ToString());
            CollectionAssert.AreEqual(Enum.GetValues(typeof(MissionId)), FirstMission.All.Select(m => m.Id).ToArray());
        }
    }
}
