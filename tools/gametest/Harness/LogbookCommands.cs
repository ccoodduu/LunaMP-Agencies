using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace LmpTestHarness
{
    /// <summary>
    /// The goals and the mission log as the window shows them. By reflection, so the harness also builds against plain LunaMultiplayer.
    /// </summary>
    internal static class LogbookCommands
    {
        private static object Logbook => Singleton("LmpClient.Systems.Logbook.LogbookSystem");

        private static object Singleton(string type) => AccessTools.Property(AccessTools.TypeByName(type), "Singleton").GetValue(null, null);

        private static IEnumerable<object> Goals => ((IEnumerable)Traverse.Create(Logbook).Property("Goals").GetValue()).Cast<object>();

        public static object State() => new Dictionary<string, object>
        {
            ["goals"] = Goals.Select(g => new Dictionary<string, object>
            {
                ["text"] = AccessTools.Field(g.GetType(), "Text").GetValue(g),
                ["done"] = AccessTools.Field(g.GetType(), "Done").GetValue(g),
                ["doneBy"] = AccessTools.Field(g.GetType(), "DoneBy").GetValue(g),
            }).ToList(),
            ["log"] = Traverse.Create(Logbook).Property("Log").GetValue(),
        };

        /// <summary>
        /// goal Add text | goal Edit text newText | goal Tick text true | goal Delete text
        /// </summary>
        public static object Goal(string[] args)
        {
            var parameters = new List<object>();
            if (args[0] == "Add") parameters.Add(args[1]);
            else parameters.Add(Goals.First(g => (string)AccessTools.Field(g.GetType(), "Text").GetValue(g) == args[1]));
            if (args[0] == "Edit") parameters.Add(args[2]);
            if (args[0] == "Tick") parameters.Add(bool.Parse(args[2]));
            AccessTools.Method(Logbook.GetType(), args[0]).Invoke(Logbook, parameters.ToArray());
            return null;
        }

        public static object Window(string[] args)
        {
            var window = Singleton("LmpClient.Windows.Logbook.LogbookWindow");
            AccessTools.Property(window.GetType(), "Display").SetValue(window, bool.Parse(args[0]), null);
            return null;
        }
    }
}
