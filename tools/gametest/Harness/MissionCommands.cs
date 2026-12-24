using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using LmpClient.Windows.MissionControl;

namespace LmpTestHarness
{
    /// <summary>
    /// What the window of mission control shows.
    /// </summary>
    internal static class MissionCommands
    {
        public static object Report(string[] args)
        {
            var vessel = VesselCommands.Find(args[0]);
            return new Dictionary<string, object> { ["loaded"] = vessel.loaded, ["scene"] = HighLogic.LoadedScene.ToString(), ["report"] = FlightReport.Of(vessel) };
        }

        /// <summary>
        /// The flights in the open window, the chosen one first
        /// </summary>
        public static object Flights() => ((IEnumerable)AccessTools.Field(typeof(MissionControlWindow), "Flights").GetValue(null)).Cast<object>()
            .Select(f => new { Id = (Guid)AccessTools.Field(f.GetType(), "Id").GetValue(f), Pilot = (string)AccessTools.Field(f.GetType(), "Pilot").GetValue(f) })
            .OrderBy(f => f.Id != MissionControlWindow.Chosen).Select(f => new object[] { f.Id, f.Pilot }).ToList();

        public static object Throttle(string[] args)
        {
            FlightInputHandler.state.mainThrottle = float.Parse(args[0], CultureInfo.InvariantCulture);
            return null;
        }

        /// <summary>
        /// Uses up the given part of a resource.
        /// </summary>
        public static object Drain(string[] args)
        {
            foreach (var resource in FlightGlobals.ActiveVessel.parts.SelectMany(p => p.Resources).Where(r => r.resourceName == args[0]))
                resource.amount *= 1 - double.Parse(args[1], CultureInfo.InvariantCulture);
            return null;
        }
    }
}
