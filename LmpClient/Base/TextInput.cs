using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LmpClient.Base
{
    /// <summary>
    /// The text fields of LMP's windows. While somebody types, no letter flies the vessel or does anything else in KSP. Esc leaves the field.
    /// </summary>
    public static class TextInput
    {
        private const string LockName = "LMP_TypingLock";
        private const string FieldName = "LMP_Text";

        private static int _fields;
        private static int _frame = -1;

        /// <summary>
        /// Whether somebody types in one of the fields here, in the field of another mod or in one of KSP's, which has two kinds of them.
        /// </summary>
        public static bool IsTyping => IsTypingHere || GUIUtility.keyboardControl != 0 || IsTypingInKsp;

        private static bool IsTypingHere => _frame >= Time.frameCount - 1;

        private static bool IsTypingInKsp
        {
            get
            {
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

        /// <summary>Unity remembers only the last field of each name.</summary>
        private static void BeginField() => GUI.SetNextControlName(FieldName + _fields++);

        private static void EndField()
        {
            if (GUI.GetNameOfFocusedControl() != FieldName + (_fields - 1)) return;
            _frame = Time.frameCount;
            if (Event.current.type != EventType.KeyDown || Event.current.keyCode != KeyCode.Escape) return;
            GUI.FocusControl(null);
            Event.current.Use();
        }

        /// <summary>Called for every event before the windows are drawn</summary>
        internal static void BeginWindows() => _fields = 0;

        /// <summary>
        /// A click beside all windows leaves the field.
        /// </summary>
        internal static void EndWindows(bool mouseIsOverWindow)
        {
            if (IsTypingHere && !mouseIsOverWindow && Event.current.type == EventType.MouseDown) GUI.FocusControl(null);
        }

        internal static void Update() => WindowLock.Set(LockName, IsTypingHere ? WindowLock.Typing : ControlTypes.None);
    }
}
