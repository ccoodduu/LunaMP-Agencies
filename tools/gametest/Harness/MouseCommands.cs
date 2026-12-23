using HarmonyLib;
using LmpClient.Windows.Status;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace LmpTestHarness
{
    /// <summary>
    /// Clicks on a button of LMP as a player does: the window of the game gets the mouse, and the button is found where it was drawn.
    /// </summary>
    internal static class MouseCommands
    {
        private const uint Move = 0x200, LeftDown = 0x201, LeftUp = 0x202;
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

        /// <summary>How far the last click came</summary>
        public static string State { get; private set; } = string.Empty;

        public static object Click(MonoBehaviour owner, string button)
        {
            ButtonsAreDrawn.Patch();
            _button = button;
            _place = null;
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
            if (window == IntPtr.Zero)
            {
                State = "no window";
                yield break;
            }

            var interval = OnDemandRendering.renderFrameInterval;
            OnDemandRendering.renderFrameInterval = 1;
            var began = Time.unscaledTime;
            while (_place == null && Time.unscaledTime < began + 60) yield return null;
            if (_place != null) yield return Click(window);
            else State = "the button is not drawn";
            _button = null;
            OnDemandRendering.renderFrameInterval = interval;
        }

        private static IEnumerator Click(IntPtr window)
        {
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
            State += $", clicked at {inWindow}, the mouse is at {cursor}";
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
                if (_button != null && text == _button && type == EventType.Repaint)
                    _place = GUIUtility.GUIToScreenPoint(GUILayoutUtility.GetLastRect().center);
                return clicked;
            }
        }
    }
}
