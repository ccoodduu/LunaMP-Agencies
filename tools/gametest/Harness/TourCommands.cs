using HarmonyLib;
using LmpClient;
using LmpClient.Systems.SettingsSys;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// What a player meets: the first dialog, the list of servers, messages on the screen, and where the windows are.
    /// </summary>
    internal static class TourCommands
    {
        private static readonly List<string> Seen = new List<string>();

        public static object Run(string[] args)
        {
            switch (args[0])
            {
                case "disclaimer":
                    if (args.Length > 1) PopupDialog.DismissPopup("DisclaimerWindow");
                    else AccessTools.Method(AccessTools.TypeByName("LmpClient.Utilities.DisclaimerDialog"), "SpawnDialog").Invoke(null, null);
                    return null;
                case "server": // name, address, port
                    SettingsSystem.CurrentSettings.Servers.Clear();
                    if (args.Length > 1) SettingsSystem.CurrentSettings.Servers.Add(new ServerEntry { Name = args[1], Address = args[2], Port = int.Parse(args[3]) });
                    return null;
                case "name":
                    SettingsSystem.CurrentSettings.PlayerName = args[1];
                    return null;
                case "size": // of the screen
                    Screen.SetResolution(int.Parse(args[1]), int.Parse(args[2]), false);
                    return null;
                case "places": // the windows open where they do on the first start
                    foreach (var window in Windows) Traverse.Create(window).Property("Initialized").SetValue(false);
                    return null;
                case "windows": // that are open, and their places
                    return Windows.Where(w => (bool)Traverse.Create(w).Property("Display").GetValue())
                        .ToDictionary(w => w.GetType().Name, w => Numbers((Rect)AccessTools.Field(w.GetType(), "WindowRect").GetValue(w)));
                case "messages": // that came since the last question
                    var seen = Seen.ToList();
                    Seen.Clear();
                    return seen;
                default:
                    throw new ArgumentException(args[0]);
            }
        }

        private static IEnumerable<object> Windows => ((IEnumerable)AccessTools.Field(AccessTools.TypeByName("LmpClient.Windows.WindowsHandler"), "Windows").GetValue(null)).Cast<object>();

        private static int[] Numbers(Rect place) => new[] { (int)place.x, (int)place.y, (int)place.width, (int)place.height };

        [HarmonyPatch]
        private static class Remember
        {
            private static MethodBase TargetMethod() => AccessTools.GetDeclaredMethods(typeof(ScreenMessages)).Single(m => m.Name == "PostMessage" && m.GetParameters().Length == 6);

            private static void Postfix(string msg, float duration, ScreenMessageStyle style, ScreenMessage __result)
            {
                if (Seen.Count > 0 && Seen[Seen.Count - 1].EndsWith(msg)) return;
                Seen.Add($"{(__result == null ? "LOST " : "")}{style} {duration:0.#} s: {msg}");
                if (Seen.Count > 200) Seen.RemoveAt(0);
            }
        }
    }
}
