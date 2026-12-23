using LmpCommon.Craft;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Linq;

namespace LmpCommonTest
{
    /// <summary>
    /// The crafts that come with KSP. They are not in this repository, so the test runs only where the game tests have their installs.
    /// </summary>
    [TestClass]
    public class StockCraftTest
    {
        [TestMethod]
        public void EveryStockCraftCanBeBuiltTogether()
        {
            var ships = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "KSP-TestInstalls", "ksp", "Ships");
            if (!Directory.Exists(ships)) Assert.Inconclusive($"There is no KSP in {ships}");

            var faults = Directory.GetFiles(ships, "*.craft", SearchOption.AllDirectories)
                .Select(file => new { Name = Path.GetFileName(file), Fault = CraftCheck.FindFault(File.ReadAllText(file), _ => true) }).ToList();
            Assert.IsTrue(faults.Count > 40);
            Assert.AreEqual(string.Empty, string.Join("\n", faults.Where(f => f.Fault != null).Select(f => $"{f.Name}: {f.Fault}")));
        }
    }
}
