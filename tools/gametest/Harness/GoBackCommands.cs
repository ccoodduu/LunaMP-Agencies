using System;
using System.Collections.Generic;
using HarmonyLib;
using LmpClient.Systems.Warp;

namespace LmpTestHarness
{
    /// <summary>
    /// The window for going back to a quicksave. By name, so the harness also loads in plain LunaMultiplayer.
    /// </summary>
    internal static class GoBackCommands
    {
        /// <summary>Without an argument the state, else presses a button: Accept, Decline, GiveUp on the way ("Stop this"), or GoOn while the clock stands still.</summary>
        public static object Run(string[] args)
        {
            var type = AccessTools.TypeByName("LmpClient.Systems.Quicksave.QuicksaveSystem") ?? throw new InvalidOperationException("This LMP has no common quicksave");
            var system = AccessTools.Property(type, "Singleton").GetValue(null, null);
            var warp = AccessTools.Property(typeof(WarpSystem), "SharedWarp").GetValue(WarpSystem.Singleton, null);
            if (args.Length > 0)
            {
                var target = args[0] == "GoOn" ? warp : args[0] == "GiveUp" ? AccessTools.Property(type, "Homecoming").GetValue(system, null) : system;
                AccessTools.Method(target.GetType(), args[0]).Invoke(target, null);
                return null;
            }

            var state = AccessTools.Property(type, "State").GetValue(system, null);
            var home = AccessTools.Property(type, "Homecoming").GetValue(system, null);
            object Field(string name) => state == null ? null : AccessTools.Field(state.GetType(), name).GetValue(state);
            return new Dictionary<string, object>
            {
                ["state"] = Field("State")?.ToString(),
                ["proposer"] = Field("Proposer"),
                ["missing"] = Field("Missing"),
                ["notice"] = Field("Notice")?.ToString(),
                ["point"] = Field("Point"),
                ["underway"] = AccessTools.Property(home.GetType(), "UnderWay").GetValue(home, null),
                ["status"] = AccessTools.Property(home.GetType(), "Status").GetValue(home, null),
                ["holding"] = AccessTools.Property(warp.GetType(), "StandsStill").GetValue(warp, null),
                ["paused"] = FlightDriver.Pause,
            };
        }
    }
}
