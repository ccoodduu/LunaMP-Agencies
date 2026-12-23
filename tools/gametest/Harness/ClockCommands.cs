using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using LmpClient.Systems.TimeSync;
using LmpClient.Systems.Warp;

namespace LmpTestHarness
{
    /// <summary>
    /// Warp like a player does. The shared clock is read by reflection, so the harness also loads in plain LunaMultiplayer.
    /// </summary>
    internal static class ClockCommands
    {
        public static object Rate(string[] args)
        {
            TimeWarp.SetRate(int.Parse(args[0]), false);
            return null;
        }

        public static object WarpTo(string[] args)
        {
            TimeWarp.fetch.WarpTo(double.Parse(args[0], CultureInfo.InvariantCulture));
            return null;
        }

        private static double _behind;

        /// <summary>
        /// Holds this game's clock behind the server's, as after a hitch or on a slow connection.
        /// </summary>
        public static object Behind(string[] args)
        {
            _behind = double.Parse(args[0], CultureInfo.InvariantCulture);
            return null;
        }

        [HarmonyPatch(typeof(WarpSystem), "GetSubspaceTime")]
        private static class SlowClock
        {
            private static void Postfix(ref double __result) => __result -= _behind;
        }

        public static object Clock()
        {
            var shared = AccessTools.Property(typeof(WarpSystem), "SharedWarp")?.GetValue(WarpSystem.Singleton, null);
            var state = shared == null ? null : AccessTools.Property(shared.GetType(), "State").GetValue(shared, null);
            object Field(string name) => state == null ? null : AccessTools.Field(state.GetType(), name).GetValue(state);
            var plan = shared == null ? null : AccessTools.Field(shared.GetType(), "_plan").GetValue(shared);
            var server = TimeSyncSystem.ServerClockSec;
            var ut = Planetarium.GetUniversalTime();
            return new Dictionary<string, object>
            {
                ["ut"] = ut,
                ["difference"] = ut - server,
                ["planned"] = plan == null ? (object)null : (double)AccessTools.Method(plan.GetType(), "TimeAt").Invoke(plan, new object[] { server }) - ut,
                ["rate"] = Planetarium.TimeScale,
                ["index"] = TimeWarp.CurrentRateIndex,
                ["subspace"] = WarpSystem.Singleton.CurrentSubspace,
                ["state"] = Field("State")?.ToString(),
                ["proposer"] = Field("Proposer"),
                ["slowest"] = Field("Slowest"),
                ["notice"] = Field("Notice")?.ToString(),
                ["about"] = Field("NoticePlayers"),
                ["missing"] = Field("Missing"),
                ["id"] = Field("Id"),
            };
        }
    }
}
