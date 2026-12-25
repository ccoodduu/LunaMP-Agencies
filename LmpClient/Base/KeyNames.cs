using LmpClient.Localization;
using UnityEngine;

namespace LmpClient.Base
{
    /// <summary>
    /// What stands on a key, instead of Unity's name for it
    /// </summary>
    public static class KeyNames
    {
        public static string Of(KeyBinding binding) => binding.primary.code == KeyCode.None ? binding.name : Of(binding.primary.code);

        public static string Of(KeyCode key)
        {
            var text = LocalizationContainer.ScreenText;
            switch (key)
            {
                case KeyCode.Period: return ".";
                case KeyCode.Comma: return ",";
                case KeyCode.LeftControl: return string.Format(text.LeftKey, "Ctrl");
                case KeyCode.RightControl: return string.Format(text.RightKey, "Ctrl");
                case KeyCode.LeftShift: return string.Format(text.LeftKey, "Shift");
                case KeyCode.RightShift: return string.Format(text.RightKey, "Shift");
                case KeyCode.LeftAlt: return string.Format(text.LeftKey, "Alt");
                case KeyCode.RightAlt: return string.Format(text.RightKey, "Alt");
                case KeyCode.Return: return "Enter";
                default: return key.ToString();
            }
        }
    }
}
