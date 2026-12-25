using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LmpClient.Base
{
    /// <summary>
    /// The text fields of LMP's windows. While somebody types, no letter flies the vessel or does anything else in KSP. Esc and every click beside
    /// the field leave it, and so do a window that closes and a scene that ends: only a field that is drawn right now keeps the keys.
    /// </summary>
    public static class TextInput
    {
        private const string LockName = "LMP_TypingLock";
        private const string FieldName = "LMP_Text";

        private static int _fields;
        private static int _frame = -1;
        private static int _control;
        private static Rect _place;
        private static EventType _event;
        private static int _clickedInFrame = -1;
        private static bool _leaves;
        private static float _sceneAge;

        /// <summary>Whether the cursor is in one of the fields here</summary>
        public static bool IsTyping => _frame >= Time.frameCount - 1;

        /// <summary>Also in a field of another mod or in one of KSP's, for example the name of a craft or the search for parts. KSP has two kinds of them.</summary>
        public static bool IsTypingAnywhere
        {
            get
            {
                if (IsTyping || GUIUtility.keyboardControl != 0) return true;
                var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
                return selected != null && (selected.TryGetComponent<TMP_InputField>(out var field) && field.isFocused ||
                                            selected.TryGetComponent<InputField>(out var oldField) && oldField.isFocused);
            }
        }

        public static string Field(string text, params GUILayoutOption[] options) => Field(text, -1, options);

        public static string Field(string text, int maxLength, params GUILayoutOption[] options)
        {
            BeginField();
            text = GUILayout.TextField(text ?? string.Empty, maxLength, options);
            EndField();
            return text;
        }

        /// <summary>With more than one line</summary>
        public static string Area(string text, params GUILayoutOption[] options)
        {
            BeginField();
            text = GUILayout.TextArea(text ?? string.Empty, options);
            EndField();
            return text;
        }

        public static string Password(string text, params GUILayoutOption[] options)
        {
            BeginField();
            text = GUILayout.PasswordField(text ?? string.Empty, '*', 30, options);
            EndField();
            return text;
        }

        /// <summary>The keys belong to KSP again</summary>
        public static void Leave() => _leaves = true;

        /// <summary>Unity remembers only the last field of each name.</summary>
        private static void BeginField()
        {
            _event = Event.current.type;
            GUI.SetNextControlName(FieldName + _fields++);
        }

        private static void EndField()
        {
            if (GUI.GetNameOfFocusedControl() != FieldName + (_fields - 1)) return;
            _frame = Time.frameCount;
            _control = GUIUtility.keyboardControl;
            // The field uses the click up as well as every key, and then Unity does not tell its place.
            if (_event == EventType.MouseDown && Event.current.type == EventType.Used) _clickedInFrame = Time.frameCount;
            if (Event.current.type == EventType.Repaint)
            {
                var place = GUILayoutUtility.GetLastRect();
                var corner = GUIUtility.GUIToScreenPoint(place.position);
                _place = new Rect(corner, GUIUtility.GUIToScreenPoint(place.max) - corner);
            }

            if (_event == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape) Leave();
        }

        /// <summary>Called for every event before the windows are drawn</summary>
        internal static void BeginWindows()
        {
            _fields = 0;
            // Without this a field that vanished with its window has the cursor again as soon as the window opens.
            var isGone = !IsTyping && _control != 0;
            if (!_leaves && !isGone) return;
            if (GUIUtility.keyboardControl == _control) GUIUtility.keyboardControl = 0;
            _control = 0;
            _leaves = false;
        }

        /// <summary>
        /// Called in every frame, whatever else goes wrong. The lock stays for one frame longer than the cursor, or the Esc that leaves the field would open KSP's menu.
        /// </summary>
        internal static void Update()
        {
            // A window can stay open from one scene to the next, but who begins a flight wants to fly.
            if (Time.timeSinceLevelLoad < _sceneAge) Leave();
            _sceneAge = Time.timeSinceLevelLoad;

            var clicks = Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2);
            if (IsTyping && clicks && _clickedInFrame != Time.frameCount && !_place.Contains(new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y))) Leave();
            WindowLock.Set(LockName, IsTyping ? WindowLock.Typing : ControlTypes.None);
        }
    }
}
