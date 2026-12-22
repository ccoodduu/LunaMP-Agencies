using HarmonyLib;
using KSP.UI.Screens;
using LmpClient.Windows.BannedParts;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpTestHarness
{
    internal static class DlcCommands
    {
        private static readonly Dictionary<string, string> Before = new Dictionary<string, string>();

        public static object Editor()
        {
            EditorDriver.StartupBehaviour = EditorDriver.StartupBehaviours.START_CLEAN;
            EditorDriver.StartEditor(EditorFacility.VAB);
            return null;
        }

        /// <summary>Puts a part into the first pocket of every kerbal at home. Without a part, what was there before comes back.</summary>
        public static object Pocket(string[] args)
        {
            foreach (var kerbal in HighLogic.CurrentGame.CrewRoster.Crew)
            {
                var pocket = kerbal.KerbalInventoryModule;
                if (args.Length > 0 && pocket.storedParts.ContainsKey(0)) Before[kerbal.name] = pocket.storedParts[0].partName;
                pocket.ClearPartAtSlot(0);
                var part = args.Length > 0 ? args[0] : Before.TryGetValue(kerbal.name, out var before) ? before : null;
                if (part != null && !pocket.StoreCargoPartAtSlot(part, 0)) throw new InvalidOperationException($"{kerbal.name} cannot carry {part}");
                kerbal.SaveInventory(pocket);
            }
            return null;
        }

        /// <summary>The parts that the editor does not offer</summary>
        public static object HiddenParts()
        {
            var shown = EditorPartList.Instance.ExcludeFilters.GetFilteredList(PartLoader.LoadedPartsList);
            return PartLoader.LoadedPartsList.Except(shown).Select(p => p.name).ToList();
        }

        /// <summary>The parts in LMP's window about a refused launch. Closes the window.</summary>
        public static object RefusedParts()
        {
            var field = AccessTools.Field(typeof(BannedPartsResourcesWindow), "_bannedParts");
            var parts = field.GetValue(null);
            field.SetValue(null, new string[0]);
            BannedPartsResourcesWindow.Singleton.Display = false;
            return parts;
        }
    }
}
