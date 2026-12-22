using HarmonyLib;
using KSP.UI.Screens;
using LmpClient.Windows.BannedParts;
using System.Linq;

namespace LmpTestHarness
{
    internal static class DlcCommands
    {
        public static object Editor()
        {
            EditorDriver.StartupBehaviour = EditorDriver.StartupBehaviours.START_CLEAN;
            EditorDriver.StartEditor(EditorFacility.VAB);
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
