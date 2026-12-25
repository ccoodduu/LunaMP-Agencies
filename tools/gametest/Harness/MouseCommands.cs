using HarmonyLib;
using LmpClient.Windows.Status;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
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
        private const uint Move = 0x200, LeftDown = 0x201, LeftUp = 0x202, KeyDown = 0x100, KeyUp = 0x101;
        private const int FramesPerStep = 5;

        [DllImport("user32.dll")] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string type, string title);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentProcessId();
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr buttons, IntPtr place);
        [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint key, uint kind);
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

        /// <summary>
        /// Presses the button of the mouse at the first place and lets it go at the last one. Pixels from the top left corner of the window.
        /// </summary>
        public static object Drag(MonoBehaviour owner, string[] places)
        {
            var numbers = places.Select(int.Parse).ToArray();
            return Run(owner, window => Drag(window, Enumerable.Range(0, numbers.Length / 2).Select(i => new Vector2Int(numbers[2 * i], numbers[2 * i + 1])).ToArray()));
        }

        /// <summary>
        /// Keeps keys down for so many seconds, for example Ctrl+Y. With 0 seconds it is as short as a tap can be
        /// </summary>
        public static object Hold(MonoBehaviour owner, string keys, float seconds) => Run(owner, window => Hold(window, keys.Split('+'), seconds));

        /// <summary>What Unity saw of the keys that were held the last time</summary>
        public static string Held { get; private set; }

        /// <summary>Presses keys one after the other, each a letter, a digit, space, enter or escape. Or one function key such as F2</summary>
        public static object Type(MonoBehaviour owner, string keys) => Run(owner, window => Type(window, keys));

        private static object Run(MonoBehaviour owner, Func<IntPtr, IEnumerator> action)
        {
            State = "";
            owner.StartCoroutine(Draw(action));
            return null;
        }

        private static IEnumerator Draw(Func<IntPtr, IEnumerator> action)
        {
            var window = OwnWindow();
            var wereDrawn = OnlyWindows.AreDrawn;
            OnlyWindows.Draw(true);
            for (var i = 0; i < FramesPerStep; i++) yield return null;
            if (window != IntPtr.Zero) yield return action(window);
            OnlyWindows.Draw(wereDrawn);
            State = window == IntPtr.Zero ? "no window" : "done";
        }

        private static IEnumerator Drag(IntPtr window, Vector2Int[] places)
        {
            for (var step = 0; step <= places.Length + 1; step++)
            {
                var place = places[Mathf.Clamp(step - 1, 0, places.Length - 1)];
                var onScreen = place;
                ClientToScreen(window, ref onScreen);
                SetCursorPos(onScreen.x, onScreen.y);
                var where = (IntPtr)(place.y << 16 | place.x);
                PostMessage(window, Move, (IntPtr)(step > 1 && step <= places.Length ? 1 : 0), where);
                for (var i = 0; i < FramesPerStep; i++) yield return null;
                if (step == 1) PostMessage(window, LeftDown, (IntPtr)1, where);
                if (step == places.Length) PostMessage(window, LeftUp, IntPtr.Zero, where);
                for (var i = 0; i < FramesPerStep; i++) yield return null;
            }
        }

        private static IEnumerator Type(IntPtr window, string keys)
        {
            var isFunctionKey = keys.Length > 1 && keys[0] == 'F' && keys.Skip(1).All(char.IsDigit);
            var codes = isFunctionKey ? new[] { (uint)(0x6F + int.Parse(keys.Substring(1))) } : keys.ToUpperInvariant().Select(k => (uint)k).ToArray();
            foreach (var code in codes)
            {
                var scan = MapVirtualKey(code, 0) << 16 | 1;
                PostMessage(window, KeyDown, (IntPtr)code, (IntPtr)scan);
                for (var i = 0; i < FramesPerStep; i++) yield return null;
                PostMessage(window, KeyUp, (IntPtr)code, (IntPtr)(int)(scan | 0xC0000000));
                for (var i = 0; i < FramesPerStep; i++) yield return null;
            }
        }

        private static IEnumerator Hold(IntPtr window, string[] keys, float seconds)
        {
            var codes = keys.Select(key => key == "Ctrl" ? 0x11u : key[0]).ToArray();
            foreach (var code in codes)
            {
                PostMessage(window, KeyDown, (IntPtr)code, (IntPtr)(MapVirtualKey(code, 0) << 16 | 1));
                yield return null;
            }

            yield return null;
            Held = string.Join(" ", new[] { KeyCode.LeftControl, KeyCode.Y, KeyCode.N }.Where(Input.GetKey));
            for (var began = Time.realtimeSinceStartup; Time.realtimeSinceStartup < began + seconds;) yield return null;
            foreach (var code in codes.Reverse()) PostMessage(window, KeyUp, (IntPtr)code, (IntPtr)(int)(MapVirtualKey(code, 0) << 16 | 0xC0000001));
            for (var i = 0; i < FramesPerStep; i++) yield return null;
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
                var kinds = new[] { typeof(string), typeof(GUIContent) }.ToDictionary(
                    text => AccessTools.Method(typeof(GUILayout), nameof(GUILayout.Button), new[] { text, typeof(GUILayoutOption[]) }),
                    text => AccessTools.Method(typeof(ButtonsAreDrawn), nameof(Button), new[] { text, typeof(GUILayoutOption[]) }));
                foreach (var instruction in instructions)
                {
                    if (instruction.opcode == OpCodes.Call && kinds.TryGetValue((MethodInfo)instruction.operand, out var own)) instruction.operand = own;
                    yield return instruction;
                }
            }

            private static bool Button(string text, GUILayoutOption[] options) => Button(new GUIContent(text), options);

            private static bool Button(GUIContent text, GUILayoutOption[] options)
            {
                var type = Event.current.type;
                var clicked = GUILayout.Button(text, options);
                if (_button != null && text.text == _button && type == EventType.Repaint)
                    _place = GUIUtility.GUIToScreenPoint(GUILayoutUtility.GetLastRect().center);
                return clicked;
            }
        }
    }
}
