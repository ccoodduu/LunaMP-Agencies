using LmpClient.Systems.Report;
using LmpClient.Systems.SettingsSys;
using LmpClient.Windows.Report;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace LmpTestHarness
{
    /// <summary>
    /// The key, the window and the options of a report. A picture needs an instance that draws every frame meanwhile.
    /// </summary>
    internal static class ReportCommands
    {
        private static float _longestFrame;

        public static void Watch() => _longestFrame = Mathf.Max(_longestFrame, Time.unscaledDeltaTime);

        public static object Run(string[] args)
        {
            var system = ReportSystem.Singleton;
            var text = string.Join(" ", args.Skip(1).ToArray());
            switch (args[0])
            {
                case "press": Harness.HoldKey(ReportSystem.Key, 0.2f); break;
                case "hold": Harness.HoldKey(ReportSystem.Key, 3); break;
                case "make": system.Make(text); break;
                case "whenback": system.WhenBack(text); ReportWindow.Singleton.Display = false; break;
                case "close": ReportWindow.Singleton.Display = false; break;
                case "share": SettingsSystem.CurrentSettings.ShareReports = bool.Parse(text); break;
                case "say": Debug.Log(text); break;
                case "fail": Debug.LogException(new System.InvalidOperationException(text)); break;
                case "draw": OnDemandRendering.renderFrameInterval = bool.Parse(text) ? 1 : int.MaxValue; break;
            }

            var longest = _longestFrame;
            _longestFrame = 0;
            return new Dictionary<string, object>
            {
                ["step"] = system.Step.ToString(),
                ["window"] = ReportWindow.Singleton.Display,
                ["notice"] = system.Notice,
                ["file"] = system.File,
                ["fileOnServer"] = system.FileOnServer,
                ["missing"] = system.Missing,
                ["progress"] = system.Progress.ToDictionary(p => p.Key == "" ? "server" : p.Key, p => p.Value),
                ["longestFrame"] = longest,
                ["said"] = ScreenMessages.Instance.ActiveMessages.Select(m => m.message).ToArray(),
            };
        }
    }
}
