using HarmonyLib;
using KSP.UI.Screens;
using LmpClient.Windows.BannedParts;
using System;
using System.Linq;

namespace LmpTestHarness
{
    internal static class DlcCommands
    {
        /// <param name="args">Anything: with the craft that was left on the drawing board, as when a player clicks the VAB</param>
        public static object Editor(string[] args)
        {
            GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE); // as KSP does when a player clicks the VAB
            EditorDriver.StartupBehaviour = args.Length > 0 && ShipConstruction.ShipConfig != null && ShipConstruction.ShipType == EditorFacility.VAB
                ? EditorDriver.StartupBehaviours.LOAD_FROM_CACHE : EditorDriver.StartupBehaviours.START_CLEAN;
            EditorDriver.StartEditor(EditorFacility.VAB);
            return null;
        }

        /// <summary>Puts a part into the first pocket of every kerbal in the crew. KSP empties the pockets when a kerbal gets a seat.</summary>
        public static void Pocket(VesselCrewManifest crew, string part)
        {
            foreach (var kerbal in crew.GetAllCrew(false))
            {
                var pocket = kerbal.KerbalInventoryModule;
                pocket.ClearPartAtSlot(0);
                if (!pocket.StoreCargoPartAtSlot(part, 0)) throw new InvalidOperationException($"{kerbal.name} cannot carry {part}");
                kerbal.SaveInventory(pocket);
            }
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
