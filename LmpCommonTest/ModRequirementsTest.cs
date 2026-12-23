using LmpCommon.ModFile;
using LmpCommon.ModFile.Structure;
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
            MandatoryParts = { new MandatoryPart { PartName = "bigTank", Text = "SomeParts" }, new MandatoryPart { PartName = "smallTank", Text = "SomeParts" } },
            MandatoryPlugins = { Plugin("B9PartSwitch/Plugins/B9PartSwitch.dll"), Plugin("Waterfall/Plugins/Waterfall.dll"), Plugin("FreeIva/FreeIva.dll") },
            OptionalPlugins = { Plugin("KerbalKonstructs/KK.dll"), Plugin("PlanetShine/PlanetShine.dll"), Plugin("SomeWindow/Window.dll"), Plugin("ModuleManager.4.2.3.dll") },
            AllowedParts = { "bigTank", "smallTank", "mk1pod" },
            AllowedResources = { "Water" }
        };

        private static string[] Required(ModControlStructure mods, string[] required, string[] optional)
            => ModRequirements.Decide(mods, required, optional).Where(mod => mod.Value).Select(mod => mod.Key).ToArray();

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

        [TestMethod]
        public void TheServerKeepsWhatTheHostDecidedElsewhere()
        {
            var control = new ModControlStructure { RequiredExpansions = { "Serenity" }, ForbiddenPlugins = { new ForbiddenDllFile { FilePath = "x.dll" } }, AllowedParts = { "oldPart" } };
            var mods = Mods();
            ModRequirements.Apply(control, mods, ModRequirements.Decide(mods, None, None));

            Assert.AreEqual("Serenity", control.RequiredExpansions.Single());
            Assert.AreEqual(1, control.ForbiddenPlugins.Count);
            CollectionAssert.AreEquivalent(new[] { "B9PartSwitch/Plugins/B9PartSwitch.dll", "KerbalKonstructs/KK.dll", "ModuleManager.4.2.3.dll" }, control.MandatoryPlugins.Select(p => p.FilePath).ToArray());
            Assert.IsTrue(control.MandatoryPlugins.All(p => p.Sha == "sha of 1.0"));
            Assert.IsTrue(control.OptionalPlugins.All(p => p.Sha == null));
            CollectionAssert.AreEqual(new[] { "bigTank", "smallTank" }, control.MandatoryParts.Select(p => p.PartName).ToArray());
            CollectionAssert.IsSubsetOf(new[] { "bigTank", "mk1pod", "basicFin" }, control.AllowedParts, "The parts of the player and all stock parts");
            CollectionAssert.DoesNotContain(control.AllowedParts, "oldPart");
            CollectionAssert.IsSubsetOf(new[] { "Water", "LiquidFuel" }, control.AllowedResources);
        }

        [TestMethod]
        public void APlayerReadsWhatIsWrongWithEachMod()
        {
            var gone = Plugin("Gone/Gone.dll");
            var older = Plugin("Older/Older.dll", "1.2.3");
            var rebuilt = Plugin("Rebuilt/Rebuilt.dll", "2.0");
            var extra = Plugin("Half/Extra.dll");
            var parts = new[] { "a", "b", "c", "d", "e" }.Select(name => new MandatoryPart { PartName = name, Text = "Half" }).ToArray();
            var needed = new ModControlStructure
            {
                MandatoryPlugins = { gone, older, rebuilt, extra, Plugin("Fine/Fine.dll") },
                MandatoryParts = new List<MandatoryPart>(parts) { new MandatoryPart { PartName = "tank", Text = "Tanks" }, new MandatoryPart { PartName = "written by the host" } }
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
                needed.MandatoryParts.Where(p => p.PartName != "e").ToArray()));
        }
    }
}
