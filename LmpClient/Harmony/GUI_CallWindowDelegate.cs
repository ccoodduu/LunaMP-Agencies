using HarmonyLib;
using LmpClient.Systems.Report;
using UnityEngine;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// While a picture for a report is taken, what is in LMP's windows is as transparent as their frames. Unity draws it after all the windows
    /// have been opened, and has forgotten the colour by then.
    /// </summary>
    [HarmonyPatch(typeof(GUI))]
    [HarmonyPatch("CallWindowDelegate")]
    public class GUI_CallWindowDelegate
    {
        private static bool IsHidden(int id) => ReportPicture.IsBeingTaken && id >= MainSystem.WindowOffset && id < MainSystem.WindowOffset + 10000;

        [HarmonyPrefix]
        private static void PrefixCallWindowDelegate(int id)
        {
            if (IsHidden(id)) GUI.color = Color.clear;
        }

        [HarmonyPostfix]
        private static void PostfixCallWindowDelegate(int id)
        {
            if (IsHidden(id)) GUI.color = Color.white;
        }
    }
}
