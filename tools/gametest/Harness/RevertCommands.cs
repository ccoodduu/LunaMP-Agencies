using System;
using System.Collections.Generic;
using HarmonyLib;
using KSP.UI.Dialogs;
using UnityEngine;
using UnityEngine.Events;

namespace LmpTestHarness
{
    /// <summary>
    /// KSP's own buttons to revert a flight.
    /// </summary>
    internal static class RevertCommands
    {
        private static FlightResultsDialog Results => UnityEngine.Object.FindObjectOfType<FlightResultsDialog>();

        private static bool ToLaunch => HighLogic.CurrentGame.Parameters.Flight.CanRestart && FlightDriver.CanRevertToPostInit;

        private static bool ToEditor => HighLogic.CurrentGame.Parameters.Flight.CanLeaveToEditor && FlightDriver.CanRevertToPrelaunch && ShipConstruction.ShipConfig != null;

        /// <summary>What the pause menu offers, how long ago it says that the launch was, and whether the window after a crash is open.</summary>
        public static object Offered() => new Dictionary<string, object>
        {
            ["launch"] = ToLaunch,
            ["editor"] = ToEditor ? ShipConstruction.ShipType.ToString() : null,
            ["secondsAgo"] = FlightDriver.PostInitState == null ? (double?)null : Planetarium.GetUniversalTime() - FlightDriver.PostInitState.UniversalTime,
            ["results"] = (bool)Results,
        };

        /// <summary>As in a game that has just started: KSP has no name for the file of the last launch before the editor was open once.</summary>
        public static object ForgetEditor()
        {
            AccessTools.Field(typeof(EditorLogic), "autoshipname").SetValue(null, null);
            return null;
        }

        /// <summary>Presses "launch" or "editor": in the window after a crash when that is open, else as the pause menu does.</summary>
        public static object Press(string[] args)
        {
            var toLaunch = args[0] == "launch";
            var results = Results;
            if (results)
            {
                var button = (Component)AccessTools.Field(typeof(FlightResultsDialog), toLaunch ? "Btn_revLaunch" : "Btn_revEditor").GetValue(results);
                if (!button.gameObject.activeSelf) throw new InvalidOperationException("The window after the crash has no such button");
                ((UnityEvent)AccessTools.Property(button.GetType(), "onClick").GetValue(button, null)).Invoke();
                return "in the window after the crash";
            }

            if (!(toLaunch ? ToLaunch : ToEditor)) throw new InvalidOperationException("The pause menu has no such button");
            if (toLaunch) FlightDriver.RevertToLaunch();
            else FlightDriver.RevertToPrelaunch(ShipConstruction.ShipType);
            return "in the pause menu";
        }
    }
}
