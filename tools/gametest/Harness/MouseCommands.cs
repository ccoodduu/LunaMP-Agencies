using HarmonyLib;
using LmpClient.Windows.Status;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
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

        [DllImport("user32.dll")] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string type, string title);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentProcessId();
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
            ButtonsAreDrawn.Patch();
            _button = button;
            _place = null;
            _events = string.Empty;
            State = "looking for the button";
            owner.StartCoroutine(Click());
            return null;
        }

        /// <summary>Both games run at the same time.</summary>
        private static IntPtr OwnWindow()
        {
            var window = IntPtr.Zero;
            uint process;
            do
            {
                window = FindWindowEx(IntPtr.Zero, window, "UnityWndClass", null);
                GetWindowThreadProcessId(window, out process);
            } while (window != IntPtr.Zero && process != GetCurrentProcessId());
            return window;
        }

        private static IEnumerator Click()
        {
            var window = OwnWindow();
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

        private static class ButtonsAreDrawn
        {
            private static bool _isPatched;

            /// <summary>Not at the start as the other patches: the class of the window needs a running LMP.</summary>
            public static void Patch()
            {
                if (_isPatched) return;
                new HarmonyLib.Harmony("LmpTestHarness.Mouse").Patch(AccessTools.Method(typeof(StatusWindow), "DrawSharedEditor"),
                    transpiler: new HarmonyMethod(typeof(ButtonsAreDrawn), nameof(Transpiler)));
                _isPatched = true;
            }

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var original = AccessTools.Method(typeof(GUILayout), nameof(GUILayout.Button), new[] { typeof(string), typeof(GUILayoutOption[]) });
                foreach (var instruction in instructions)
                {
                    if (instruction.opcode == OpCodes.Call && (MethodInfo)instruction.operand == original)
                        instruction.operand = AccessTools.Method(typeof(ButtonsAreDrawn), nameof(Button));
                    yield return instruction;
                }
            }

            private static bool Button(string text, GUILayoutOption[] options)
            {
                var type = Event.current.type;
                var clicked = GUILayout.Button(text, options);
                if (_button == null) return clicked;

                if (!_events.Contains(type.ToString())) _events += type + " ";
                if (text == _button && type != EventType.Layout && type != EventType.Used)
                    _place = GUIUtility.GUIToScreenPoint(GUILayoutUtility.GetLastRect().center);
                return clicked;
            }
        }
    }
}
