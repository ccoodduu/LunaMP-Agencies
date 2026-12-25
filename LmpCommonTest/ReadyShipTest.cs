using LmpClient.Localization.Structures;
using LmpCommon.Missions;
using LmpCommon.Xml;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace LmpCommonTest
{
    /// <summary>
    /// What the page of the first missions shows: a text for everything, and the files of the ready ships.
    /// </summary>
    [TestClass]
    public class ReadyShipTest
    {
        private static string Client([CallerFilePath] string here = null) => Path.Combine(Path.GetDirectoryName(here), "..", "LmpClient");

        private static IEnumerable<string> Ships => FirstMission.All.Select(m => m.ReadyShip).Where(s => s != null).Distinct();

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void EveryMissionStepAndShipHasItsTexts(bool danish)
        {
            var texts = danish ? LunaXmlSerializer.ReadXmlFromString<FirstMissionText>(File.ReadAllText(Path.Combine(Client(), "Localization/XML/Danish/FirstMissionText.xml"))
                .Replace("utf-16", "utf-8")) : new FirstMissionText();
            // The words in braces that the client replaces by keys
            var keys = Regex.Matches(File.ReadAllText(Path.Combine(Client(), "Systems/Logbook/MissionKeys.cs")), @"\[""(\w+)""\]").Select(m => m.Groups[1].Value).ToHashSet();
            void HasOnlyKeys(string text)
            {
                foreach (Match word in Regex.Matches(text, @"\{(\w*)\}")) Assert.IsTrue(keys.Contains(word.Groups[1].Value), $"{word.Value} in: {text}");
            }

            HasOnlyKeys(texts.HowToFlyText);
            foreach (var mission in FirstMission.All)
            {
                Assert.IsNotNull(texts.Of(mission.Id));
                Assert.IsNotNull(texts.WhatFor(mission.Id));
                Assert.IsNotNull(texts.WhoDoes(mission.Id));
                foreach (var step in mission.Steps)
                {
                    Assert.IsNotNull(texts.Of(step));
                    HasOnlyKeys(texts.How(mission, step));
                }
            }

            foreach (var ship in Ships) Assert.IsNotNull(texts.About(ship));
        }

        /// <summary>
        /// KSP reads the files only in the game. A name that is written wrong would make it refuse the ship.
        /// </summary>
        [TestMethod]
        public void EveryReadyShipIsThereAndHoldsTogether()
        {
            var folder = Path.Combine(Client(), "Resources/ReadyShips");
            CollectionAssert.AreEquivalent(Ships.ToArray(), Directory.GetFiles(folder).Select(Path.GetFileNameWithoutExtension).ToArray());
            foreach (var ship in Ships)
            {
                var craft = File.ReadAllText(Path.Combine(folder, $"{ship}.craft"));
                StringAssert.StartsWith(craft, $"ship = {ship}\n");
                var parts = Regex.Matches(craft, @"^\tpart = (\S+)$", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToArray();
                var links = Regex.Matches(craft, @"^\tlink = (\S+)$", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToArray();
                Assert.AreEqual(parts.Length, parts.Distinct().Count(), ship);
                CollectionAssert.AreEquivalent(parts.Skip(1).ToArray(), links, $"{ship}: every part except the first one hangs on exactly one other");
                // Without its node KSP does not prepare the module, and the port finds no other when somebody launches the file as it is.
                Assert.AreEqual(parts.Count(p => p.StartsWith("dockingPort")), Regex.Matches(craft, "name = ModuleDockingNode$", RegexOptions.Multiline).Count, ship);
            }
        }
    }
}
