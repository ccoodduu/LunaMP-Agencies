using System.Collections.Generic;
using HarmonyLib;
using LmpClient;
using LmpClient.Systems.AgenciesUpdate;
using LmpClient.Systems.Hosting;
using LmpClient.Systems.SettingsSys;
using LmpClient.Windows.Update;
using LmpCommon.Agency;

namespace LmpTestHarness
{
    /// <summary>
    /// Updates of the game and of its server. A web server on this computer stands in for GitHub, which the client does not allow by itself.
    /// </summary>
    internal static class UpdateCommands
    {
        private static string _standIn;

        public static object Run(string[] args)
        {
            switch (args[0])
            {
                case "from":
                    if (_standIn == null)
                        new HarmonyLib.Harmony("LmpTestHarness.Update").Patch(AccessTools.Method("LmpClient.Systems.AgenciesUpdate.ReleasePackage:NewGet"),
                            new HarmonyMethod(typeof(UpdateCommands), nameof(AskStandIn)));
                    _standIn = $"http://127.0.0.1:{args[1]}/";
                    break;
                case "linux": // the game then thinks that it is not on Windows, where the installer does not run
                    new HarmonyLib.Harmony("LmpTestHarness.Linux").Patch(AccessTools.PropertyGetter(typeof(AgenciesUpdateClient), nameof(AgenciesUpdateClient.CanInstall)),
                        new HarmonyMethod(typeof(UpdateCommands), nameof(No)));
                    SettingsSystem.CurrentSettings.AgenciesAutoUpdate = true;
                    break;
                case "check": MainSystem.Singleton.StartCoroutine(AgenciesUpdateClient.CheckOnBoot()); break;
                case "game": AgenciesUpdateClient.StartDownload(UpdateWindow.Info); break;
                case "offer": // so that the window has something to show
                    UpdateWindow.Show(new AgenciesReleaseInfo { Build = AgenciesBuild.Number + 1, Changelog = "Something new" }, null);
                    break;
                case "server": HostSystem.Singleton.UpdateServer(); break;
            }

            return new Dictionary<string, object>
            {
                ["build"] = AgenciesRelease.ParseBuild(AgenciesBuild.Tag),
                ["offered"] = UpdateWindow.Info?.Build,
                ["changelog"] = UpdateWindow.Info?.Changelog,
                ["status"] = UpdateWindow.Status,
                ["failure"] = UpdateWindow.Failure,
                ["shown"] = UpdateWindow.Singleton.Display,
                ["serverBuild"] = HostSystem.Singleton.ServerBuild,
                ["updatesServer"] = HostSystem.Singleton.IsUpdating,
                ["serverFailure"] = HostSystem.Singleton.Failure,
            };
        }

        private static bool No(ref bool __result) => __result = false;

        private static void AskStandIn(ref string url) => url = url.Replace("https://", _standIn);
    }
}
