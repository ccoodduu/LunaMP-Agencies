using KSP.UI.Screens.DebugToolbar;
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace LmpClient.Systems.Report
{
    public static class ReportPicture
    {
        private const int LongerSide = 1280;

        /// <summary>
        /// Nothing of LMP is drawn, because its windows show the chat, the addresses of servers, and markers and goals that are only for one agency
        /// </summary>
        public static bool IsBeingTaken { get; private set; }

        /// <summary>
        /// The log in the console is not cleaned.
        /// </summary>
        private static bool ConsoleIsOpen
        {
            get
            {
                var console = UnityEngine.Object.FindObjectOfType<DebugScreen>();
                return console != null && console.isShown;
            }
        }

        /// <summary>
        /// Takes a picture of the screen when the frame is finished
        /// </summary>
        /// <param name="taken">Gets a JPG, or null when the game draws nothing or shows what does not belong in a report</param>
        public static IEnumerator Take(Action<byte[]> taken)
        {
            if (Application.isBatchMode || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || ConsoleIsOpen)
            {
                taken(null);
                yield break;
            }

            // What is said in the chat is also shown for some seconds in the upper left corner.
            var messages = ScreenMessages.Instance == null || ScreenMessages.Instance.upperLeft == null ? null : ScreenMessages.Instance.upperLeft.gameObject;
            var showsGui = MainSystem.ToolbarShowGui;
            IsBeingTaken = true;
            MainSystem.ToolbarShowGui = false;
            if (messages != null) messages.SetActive(false);
            yield return null;
            yield return new WaitForEndOfFrame();
            IsBeingTaken = false;
            MainSystem.ToolbarShowGui = showsGui;
            if (messages != null) messages.SetActive(true);

            byte[] picture = null;
            try
            {
                picture = Take();
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: No picture for the report: {e}");
            }

            taken(picture);
        }

        private static byte[] Take()
        {
            var screen = ScreenCapture.CaptureScreenshotAsTexture();
            var scale = Mathf.Min(1, (float)LongerSide / Mathf.Max(screen.width, screen.height));
            var small = RenderTexture.GetTemporary(Mathf.RoundToInt(screen.width * scale), Mathf.RoundToInt(screen.height * scale));
            Graphics.Blit(screen, small);
            var active = RenderTexture.active;
            RenderTexture.active = small;
            var picture = new Texture2D(small.width, small.height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, small.width, small.height), 0, 0);
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(small);
            var bytes = picture.EncodeToJPG(75);
            UnityEngine.Object.Destroy(screen);
            UnityEngine.Object.Destroy(picture);
            return bytes;
        }
    }
}
