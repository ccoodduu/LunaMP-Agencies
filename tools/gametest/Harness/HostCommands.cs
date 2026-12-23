using System.Collections.Generic;
using HarmonyLib;
using LmpClient.Systems.Hosting;

namespace LmpTestHarness
{
    /// <summary>
    /// The buttons that start, join and stop a server on this computer.
    /// </summary>
    internal static class HostCommands
    {
        public static object Run(string[] args)
        {
            var system = HostSystem.Singleton;
            switch (args[0])
            {
                case "start": system.Start(args[1], args.Length > 2 ? args[2] : ""); break;
                case "join": system.Join(); break;
                case "stop": system.Stop(); break;
                case "window": AccessTools.Field(AccessTools.TypeByName("LmpClient.Windows.Hosting.HostDrawer"), "_open").SetValue(null, true); break;
            }

            return new Dictionary<string, object>
            {
                ["state"] = system.State.ToString(),
                ["canStop"] = system.CanStop,
                ["hasProgram"] = system.HasProgram,
                ["isNew"] = system.IsNew,
                ["port"] = system.Server?.Port,
                ["failure"] = system.Failure,
            };
        }
    }
}
