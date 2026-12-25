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
        /// Two can be taken at the same time: one for the player and one for the report of somebody else
        /// </summary>
        private static int _beingTaken;

        /// <summary>
        /// Nothing of LMP is visible, because its windows show the chat, the addresses of servers, and markers and goals that are only for one agency.
        /// The windows are still there: a text field that is not drawn loses the cursor, and the next letters would fly the vessel.
        /// </summary>
        public static bool IsBeingTaken => _beingTaken > 0;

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

            _beingTaken++;
            ShowMessages(false);
            yield return null;
            yield return new WaitForEndOfFrame();
            _beingTaken--;
            ShowMessages(!IsBeingTaken);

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

        /// <summary>
        /// What is said in the chat is also shown for some seconds in the upper left corner.
        /// </summary>
        private static void ShowMessages(bool shown)
        {
            if (ScreenMessages.Instance != null && ScreenMessages.Instance.upperLeft != null) ScreenMessages.Instance.upperLeft.gameObject.SetActive(shown);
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
