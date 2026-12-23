using HarmonyLib;
using LmpClient.Systems.SharedEditor;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// KSP's undo goes back to an older craft as a whole, and with it goes the work of the players who build along.
    /// </summary>
    [HarmonyPatch(typeof(EditorLogic), "RestoreState")]
    public class EditorLogic_RestoreState
    {
        [HarmonyPrefix]
        private static bool PrefixRestoreState(int offset)
        {
            if (EditorCraft.IsLoading || !SharedEditorSystem.Singleton.IsBuilding) return true;
            if (offset < 0) SharedEditorSystem.Singleton.Undo();
            return false;
        }
    }
}
