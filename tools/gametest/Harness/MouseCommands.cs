using HarmonyLib;
using System;
using System.Collections;
using System.Diagnostics;
using System.Runtime.InteropServices;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// Clicks on a button of LMP as a player does: the window of the game gets the mouse, and the button is found where it was drawn.
    /// </summary>
    internal static class MouseCommands
    {
        private const uint Move = 0x200, LeftDown = 0x201, LeftUp = 0x202, Wheel = 0x20A;
        private const int FramesPerStep = 5;

        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr buttons, IntPtr place);
        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window, ref Vector2Int place);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out Vector2Int place);

        private static string _button;
        private static Vector2? _place;
        private static string _events;

        /// <summary>How far the last click came</summary>
        public static string State { get; private set; } = string.Empty;

        public static object Click(MonoBehaviour owner, string button)
        {
            _button = button;
            _place = null;
            _events = string.Empty;
            State = "looking for the button";
            owner.StartCoroutine(Click());
            return null;
        }

        private static IEnumerator Click()
        {
            var window = Process.GetCurrentProcess().MainWindowHandle;
            for (var frame = 0; _place == null; frame++)
            {
                // Without a graphics device nothing is drawn, but every window still gets the events of the mouse.
                if (frame % 20 == 10) PostMessage(window, Wheel, (IntPtr)(120 << 16), IntPtr.Zero);
                if (frame > 200)
                {
                    State = $"the button is not drawn, buttons got the events {_events}, window {window}";
                    yield break;
                }
                yield return null;
            }

            var inWindow = new Vector2Int((int)_place.Value.x, (int)_place.Value.y);
            var onScreen = inWindow;
            ClientToScreen(window, ref onScreen);
            SetCursorPos(onScreen.x, onScreen.y);
            var place = (IntPtr)(inWindow.y << 16 | inWindow.x);
            foreach (var message in new[] { Move, LeftDown, LeftUp })
            {
                PostMessage(window, message, (IntPtr)(message == LeftDown ? 1 : 0), place);
                for (var i = 0; i < FramesPerStep; i++)
                {
                    if (message == LeftDown && Input.GetMouseButton(0)) State = $"the mouse is down at {Input.mousePosition}";
                    yield return null;
                }
            }
            GetCursorPos(out var cursor);
            State += $", clicked at {inWindow} of window {window}, the mouse is at {cursor}";
            _button = null;
        }

        [HarmonyPatch(typeof(GUILayout), "DoButton")]
        private static class ButtonIsDrawn
        {
            private static void Postfix(GUIContent content)
            {
                if (_button != null && !_events.Contains(Event.current.type.ToString())) _events += Event.current.type + " ";
                if (_button != null && content.text == _button && Event.current.type != EventType.Layout && Event.current.type != EventType.Used)
                    _place = GUIUtility.GUIToScreenPoint(GUILayoutUtility.GetLastRect().center);
            }
        }
    }
}
