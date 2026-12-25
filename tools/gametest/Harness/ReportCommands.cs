using HarmonyLib;
using KSP.UI.Screens.DebugToolbar;
using LmpClient;
using LmpClient.Systems.Chat;
using LmpClient.Systems.Report;
using LmpClient.Systems.SettingsSys;
using LmpClient.Windows.Report;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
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
        private static int _pictureFramesWhileTyping, _picturesToCome;
        private static float[] _difference;

        public static void Watch()
        {
            _longestFrame = Mathf.Max(_longestFrame, Time.unscaledDeltaTime);
            if (ReportPicture.IsBeingTaken && MouseCommands.State == "") _pictureFramesWhileTyping++;
        }

        private static ReportNotice Notice => (ReportNotice)AccessTools.Field(typeof(ReportSystem), "_notice").GetValue(ReportSystem.Singleton);

        private static void ShowConsole(bool shows)
        {
            var console = (DebugScreen)AccessTools.Field(typeof(DebugScreenSpawner), "screen").GetValue(DebugScreenSpawner.Instance);
            if (shows) console.Show();
            else console.Hide();
        }

        /// <summary>
        /// One in every frame, so that there are always two at the same time
        /// </summary>
        private static IEnumerator TakePictures(int count)
        {
            _picturesToCome = count;
            for (var i = 0; i < count; i++)
            {
                MainSystem.Singleton.StartCoroutine(ReportPicture.Take(_ => _picturesToCome--));
                yield return null;
            }
        }

        /// <summary>
        /// Closes a window and compares its place before and after: on the screen, and in the picture for a report
        /// </summary>
        private static IEnumerator Compare(string window)
        {
            _difference = null;
            var type = AccessTools.TypeByName("LmpClient.Windows." + window);
            var place = (Rect)AccessTools.Field(type, "WindowRect").GetValue(AccessTools.Property(type, "Singleton").GetValue(null, null));
            yield return new WaitForEndOfFrame();
            var screen = ScreenCapture.CaptureScreenshotAsTexture();
            Texture2D open = null, closed = null;
            yield return ReportPicture.Take(picture => open = Read(picture));
            Harness.OpenWindow(new[] { window, "false" });
            for (var i = 0; i < 5; i++) yield return null;
            yield return ReportPicture.Take(picture => closed = Read(picture));
            _difference = new[] { Difference(screen, closed, place), Difference(open, closed, place) };
        }

        private static Texture2D Read(byte[] picture)
        {
            var texture = new Texture2D(2, 2);
            texture.LoadImage(picture);
            return texture;
        }

        /// <summary>
        /// Of the brightness, on average. The pictures can have different sizes.
        /// </summary>
        private static float Difference(Texture2D a, Texture2D b, Rect place)
        {
            const int steps = 50;
            var sum = 0f;
            for (var i = 0; i < steps * steps; i++)
            {
                var x = (place.x + place.width * (i % steps + 0.5f) / steps) / Screen.width;
                var y = 1 - (place.y + place.height * (i / steps + 0.5f) / steps) / Screen.height;
                sum += Mathf.Abs(a.GetPixelBilinear(x, y).grayscale - b.GetPixelBilinear(x, y).grayscale);
            }

            return sum / (steps * steps);
        }

        /// <summary>
        /// So many megabytes of different lines, as after a long evening
        /// </summary>
        private static void Fill(int megabytes)
        {
            var random = new System.Random(1);
            for (var written = 0; written < megabytes << 20;)
            {
                for (var i = 0; i < 5000; i++)
                {
                    var line = $"[Filled]: vessel {random.Next()} of C:\\Users\\Anna Hansen\\{random.Next()} at {random.NextDouble()}, {random.NextDouble()}";
                    GameLog.Session.Write("LOG", line, "");
                    written += line.Length + 20;
                }

                GameLog.Session.Flush(System.TimeSpan.FromSeconds(10));
            }

            Debug.Log("[Filled]: done");
        }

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
                case "withoutchat": SettingsSystem.CurrentSettings.ReportsWithoutChat = bool.Parse(text); break;
                case "chat": ChatSystem.Singleton.MessageSender.SendChatMsg(text); break;
                case "tell": Notice.Tell(text); break;
                case "loadandtell": HighLogic.LoadScene(GameScenes.TRACKSTATION); Notice.Tell(text); break;
                case "console": ShowConsole(bool.Parse(text)); break;
                case "say": Debug.Log(text); break;
                case "fill": new Thread(() => Fill(int.Parse(text))) { IsBackground = true }.Start(); break;
                case "fail": Debug.LogException(new System.InvalidOperationException(text)); break;
                case "pictures": MainSystem.Singleton.StartCoroutine(TakePictures(int.Parse(text))); break;
                case "compare": MainSystem.Singleton.StartCoroutine(Compare(text)); break;
                case "draw": OnDemandRendering.renderFrameInterval = bool.Parse(text) ? 1 : int.MaxValue; break;
            }

            var longest = _longestFrame;
            var whileTyping = _pictureFramesWhileTyping;
            _longestFrame = _pictureFramesWhileTyping = 0;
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
                ["picture"] = ((byte[])AccessTools.Field(typeof(ReportSystem), "_picture").GetValue(system))?.Length ?? 0,
                ["pictureFramesWhileTyping"] = whileTyping,
                ["picturesToCome"] = _picturesToCome,
                ["difference"] = _difference,
                ["showsChatLines"] = ScreenMessages.Instance.upperLeft.gameObject.activeSelf,
                ["chat"] = ChatSystem.Singleton.Enabled ? ChatSystem.Singleton.ChatMessages.Select(m => m.Item3).ToArray() : new string[0],
                ["said"] = ScreenMessages.Instance.ActiveMessages.Select(m => m.message).ToArray(),
            };
        }
    }
}
