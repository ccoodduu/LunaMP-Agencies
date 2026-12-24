using LmpCommon.ModFile;
using LmpCommon.ModFile.Structure;
using LmpCommon.Xml;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommonTest
{
    /// <summary>
    /// The host takes over the mods of one player for everybody. A mod that is wrongly required keeps players out, and one that is wrongly
    /// optional makes vessels disappear.
    /// </summary>
    [TestClass]
    public class ModRequirementsTest
    {
        private static readonly string[] None = new string[0];

        private static DllFile Plugin(string path, string version = "1.0") => new DllFile { FilePath = path, Sha = "sha of " + version, Text = ModRequirements.Describe("Plugin", version) };

        private static ModControlStructure Mods() => new ModControlStructure
        {
            MandatoryParts = { new MandatoryPart { PartName = "bigTank", Mod = "SomeParts" }, new MandatoryPart { PartName = "smallTank", Mod = "SomeParts" } },
            MandatoryPlugins = { Plugin("B9PartSwitch/Plugins/B9PartSwitch.dll"), Plugin("Waterfall/Plugins/Waterfall.dll"), Plugin("FreeIva/FreeIva.dll") },
            OptionalPlugins = { Plugin("KerbalKonstructs/KK.dll"), Plugin("PlanetShine/PlanetShine.dll"), Plugin("SomeWindow/Window.dll"), Plugin("ModuleManager.4.2.3.dll") },
            AllowedParts = { "bigTank", "smallTank", "mk1pod" },
            AllowedResources = { "Water" }
        };

        private static string[] Required(ModControlStructure mods, string[] required, string[] optional)
            => ModRequirements.Decide(new ModControlStructure(), mods, required, optional).Where(mod => mod.Value).Select(mod => mod.Key).ToArray();

        [TestMethod]
        public void WhatChangesPartsOrTheWorldIsRequired()
        {
            CollectionAssert.AreEqual(new[] { "B9PartSwitch", "KerbalKonstructs", "ModuleManager", "SomeParts" }, Required(Mods(), None, None));
            CollectionAssert.AreEqual(new[] { "B9PartSwitch", "KerbalKonstructs", "SomeWindow", "Waterfall" },
                Required(Mods(), new[] { "waterfall", "SomeWindow" }, new[] { "someparts", "ModuleManager" }));
        }

        [TestMethod]
        public void SomebodyWithOnlyGraphicsNeedsNothing()
        {
            var mods = new ModControlStructure { MandatoryPlugins = { Plugin("Waterfall/Waterfall.dll") }, OptionalPlugins = { Plugin("ModuleManager.4.2.3.dll") } };
            Assert.AreEqual(0, Required(mods, None, None).Length, "ModuleManager then only patches graphics");
        }

        private static void Require(ModControlStructure control, ModControlStructure mods, params string[] optional)
            => ModRequirements.Apply(control, mods, ModRequirements.Decide(control, mods, None, optional));

        private static string[] Paths(IEnumerable<DllFile> files) => files.Select(p => p.FilePath).ToArray();

        /// <summary>The host has worked on the file: a stock part is gone, and some entries are written by hand.</summary>
        [TestMethod]
        public void TheServerKeepsWhatTheHostWrote()
        {
            var control = new ModControlStructure
            {
                RequiredExpansions = { "Serenity" },
                ForbiddenPlugins = { new ForbiddenDllFile { FilePath = "x.dll" } },
                MandatoryPlugins =
                {
                    new DllFile { FilePath = "OnlyHost/OnlyHost.dll", Link = "where to get it" },
                    new DllFile { FilePath = "b9partswitch/plugins/b9partswitch.dll", Text = "any version" },
                    new DllFile { FilePath = "PlanetShine/PlanetShine.dll", Sha = "sha of 0.9", Link = "shine" }
                },
                OptionalPlugins = { new DllFile { FilePath = "Window/OfSomebodyElse.dll" } },
                MandatoryParts = { new MandatoryPart { PartName = "smallTank", Text = "needed for the race" } },
                AllowedParts = { "mk1pod", "bigTank" },
                AllowedResources = { "LiquidFuel" }
            };
            Require(control, Mods());

            Assert.AreEqual("Serenity", control.RequiredExpansions.Single());
            Assert.AreEqual(1, control.ForbiddenPlugins.Count);
            CollectionAssert.AreEquivalent(new[] { "OnlyHost/OnlyHost.dll", "b9partswitch/plugins/b9partswitch.dll", "PlanetShine/PlanetShine.dll", "KerbalKonstructs/KK.dll",
                "ModuleManager.4.2.3.dll" }, Paths(control.MandatoryPlugins));
            Assert.IsNull(control.MandatoryPlugins.Single(p => p.Text == "any version").Sha);
            var shine = control.MandatoryPlugins.Single(p => p.Link == "shine");
            Assert.AreEqual("sha of 1.0", shine.Sha, "The host updated the mod");
            CollectionAssert.IsSubsetOf(new[] { "Window/OfSomebodyElse.dll", "Waterfall/Plugins/Waterfall.dll" }, Paths(control.OptionalPlugins));
            Assert.IsTrue(control.OptionalPlugins.All(p => p.Sha == null));
            CollectionAssert.AreEquivalent(new[] { "smallTank", "bigTank" }, control.MandatoryParts.Select(p => p.PartName).ToArray());
            Assert.AreEqual("needed for the race", control.MandatoryParts.Single(p => p.PartName == "smallTank").Text);
            CollectionAssert.AreEquivalent(new[] { "mk1pod", "bigTank", "smallTank" }, control.AllowedParts, "The other stock parts are still not allowed");
            CollectionAssert.AreEquivalent(new[] { "LiquidFuel", "Water" }, control.AllowedResources);
        }

        [TestMethod]
        public void AskingAgainFollowsTheModsOfThePlayer()
        {
            var control = new ModControlStructure { AllowedParts = { "mk1pod" } };
            Require(control, Mods());
            var once = LunaXmlSerializer.SerializeToXml(control);
            Require(control, Mods());
            Assert.AreEqual(once, LunaXmlSerializer.SerializeToXml(control), "Nobody is disconnected when nothing changes");

            control.AllowedParts.Remove("bigTank");
            var updated = Mods();
            updated.MandatoryParts = new List<MandatoryPart> { new MandatoryPart { PartName = "bigTank", Mod = "SomeParts" }, new MandatoryPart { PartName = "newTank", Mod = "SomeParts" } };
            updated.OptionalPlugins.RemoveAll(p => p.FilePath.StartsWith("ModuleManager"));
            updated.OptionalPlugins.Add(Plugin("ModuleManager.4.2.4.dll"));
            Require(control, updated);
            CollectionAssert.AreEquivalent(new[] { "bigTank", "newTank" }, control.MandatoryParts.Select(p => p.PartName).ToArray());
            CollectionAssert.AreEquivalent(new[] { "mk1pod", "newTank" }, control.AllowedParts, "The host has forbidden bigTank since");
            CollectionAssert.Contains(Paths(control.MandatoryPlugins), "ModuleManager.4.2.4.dll");
            CollectionAssert.DoesNotContain(Paths(control.MandatoryPlugins), "ModuleManager.4.2.3.dll");

            var without = new ModControlStructure();
            Assert.IsTrue(ModRequirements.Decide(control, without, None, None)["SomeParts"], "Only the host drops a mod");
            Require(control, without, "SomeParts", "B9PartSwitch", "KerbalKonstructs", "ModuleManager");
            Assert.AreEqual(0, control.MandatoryParts.Count + control.MandatoryPlugins.Count);
            CollectionAssert.AreEqual(new[] { "mk1pod" }, control.AllowedParts);
        }

        [TestMethod]
        public void APlayerReadsWhatIsWrongWithEachMod()
        {
            var gone = Plugin("Gone/Gone.dll");
            var older = Plugin("Older/Older.dll", "1.2.3");
            var rebuilt = Plugin("Rebuilt/Rebuilt.dll", "2.0");
            var extra = Plugin("Half/Extra.dll");
            var parts = new[] { "a", "b", "c", "d", "e" }.Select(name => new MandatoryPart { PartName = name, Mod = "Half" }).ToArray();
            var needed = new ModControlStructure
            {
                MandatoryPlugins = { gone, older, rebuilt, extra, Plugin("Fine/Fine.dll") },
                MandatoryParts = new List<MandatoryPart>(parts) { new MandatoryPart { PartName = "tank", Mod = "Tanks" }, new MandatoryPart { PartName = "written by the host", Text = "get it in the forum" } }
            };
            CollectionAssert.AreEquivalent(new[]
            {
                "Gone is missing",
                "Older: this server has version 1.2.3, you have 1.2.2",
                "Rebuilt: you have another file Rebuilt/Rebuilt.dll",
                "Half: the file Half/Extra.dll is missing",
                "Half: 4 parts are missing (a, b, c, ...)",
                "Tanks is missing",
                "1 part is missing (written by the host)",
            }, ModRequirements.Problems(needed, new[] { gone, extra }, new Dictionary<DllFile, string> { [older] = "1.2.2", [rebuilt] = "2.0" },
                needed.MandatoryParts.Where(p => p.PartName != "e").ToArray(), new ModProblemText()));
        }
    }
}
