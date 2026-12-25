using HarmonyLib;
using KSP.UI;
using KSP.UI.Screens;
using LmpClient;
using LmpClient.Base;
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
                case "welcome": // opens at the next join
                    Traverse.Create(SettingsSystem.CurrentSettings).Property("WelcomeShown").SetValue(false);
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
                case "scale": // of KSP's UI, 1 for 100 percent. Answers with the one of LMP's windows
                    GameSettings.UI_SCALE = float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture);
                    UIMasterController.Instance.SetScale(GameSettings.UI_SCALE);
                    return Ui.Scale;
                case "places": // the windows open where they do on the first start
                    foreach (var window in Windows) Traverse.Create(window).Property("Initialized").SetValue(false);
                    return null;
                case "forget": // where the player put the windows
                    SettingsSystem.CurrentSettings.WindowPlaces.Clear();
                    SettingsSystem.SaveSettings();
                    foreach (var window in Windows) Traverse.Create(window).Property("Initialized").SetValue(false);
                    return null;
                case "windows": // that are open, and their places
                    return Windows.Where(w => (bool)Traverse.Create(w).Property("Display").GetValue())
                        .ToDictionary(w => w.GetType().Name, w => Numbers((Rect)AccessTools.Field(w.GetType(), "WindowRect").GetValue(w)));
                case "move": // a window, to a place
                    var moved = Windows.First(w => w.GetType().Name == args[1]);
                    var rect = (Rect)AccessTools.Field(moved.GetType(), "WindowRect").GetValue(moved);
                    rect.position = new Vector2(int.Parse(args[2]), int.Parse(args[3]));
                    AccessTools.Field(moved.GetType(), "WindowRect").SetValue(moved, rect);
                    return null;
                case "field": // static, of a window
                    var field = AccessTools.Field(AccessTools.TypeByName("LmpClient.Windows." + args[1]), args[2]);
                    if (args.Length > 3 && args[3] == "clear") field.SetValue(null, string.Empty);
                    return field.GetValue(null)?.ToString();
                case "button": // where LMP's button is in KSP's bar
                    var button = ApplicationLauncher.Instance.GetComponentsInChildren<ApplicationLauncherButton>().First(b => b.onTrue?.Method.Name == "HandleButtonClick");
                    var corners = new Vector3[4];
                    ((RectTransform)button.transform).GetWorldCorners(corners);
                    var middle = RectTransformUtility.WorldToScreenPoint(UIMasterController.Instance.appCanvas.worldCamera, (corners[0] + corners[2]) / 2);
                    return new[] { (int)middle.x, Screen.height - (int)middle.y, MainSystem.ToolbarShowGui ? 1 : 0 };
                case "locks": // of KSP's controls, by name
                    return InputLockManager.lockStack.Keys.ToList();
                case "throttle":
                    return FlightInputHandler.state.mainThrottle;
                case "paused": // by KSP's menu
                    return PauseMenu.exists && PauseMenu.isOpen;
                case "ui": // of KSP, which F2 hides
                    return UIMasterController.Instance.IsUIShowing;
                case "shield": // whether it keeps clicks from KSP
                    return GameObject.Find("LMP_ClickShield")?.GetComponent<UnityEngine.UI.GraphicRaycaster>().enabled;
                case "answers": // whether Y and N answer the question on top
                    var questions = (List<AnswerKeys>)AccessTools.Field(typeof(AnswerKeys), "Open").GetValue(null);
                    return questions.Count == 0 ? null : new[] { questions[0].WithYes("") != "", questions[0].WithNo("") != "" };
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
                var seen = $"{(__result == null ? "LOST " : "")}{style} {duration:0.#} s: {msg}";
                if (Seen.Count > 0 && Seen[Seen.Count - 1] == seen) return;
                Seen.Add(seen);
                if (Seen.Count > 200) Seen.RemoveAt(0);
            }
        }
    }
}
