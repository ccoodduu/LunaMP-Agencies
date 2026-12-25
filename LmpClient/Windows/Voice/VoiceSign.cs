using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Systems.PlayerColorSys;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.Voice;
using LmpCommon.Voice;
using UnityEngine;

namespace LmpClient.Windows.Voice
{
    /// <summary>
    /// At the left edge of the screen: whether the microphone is open, whether it sends, and who speaks. Stays also when the player hides the rest with F2.
    /// </summary>
    public static class VoiceSign
    {
        private const float Left = 12;
        private const float Top = 0.3f;
        private const float LineHeight = 20;
        private const float Width = 400;

        private static GUIStyle _text, _shadow;
        private static string _holdToTalk, _pattern;
        private static KeyCode _key;

        internal static void Draw()
        {
            var voice = VoiceSystem.Singleton;
            if (Event.current.type != EventType.Repaint || !voice.IsOn) return;

            if (_text == null)
            {
                _text = new GUIStyle(HighLogic.Skin.label)
                {
                    font = HighLogic.Skin.font, fontStyle = FontStyle.Bold, fontSize = 13, wordWrap = false, clipping = TextClipping.Overflow
                };
                _shadow = new GUIStyle(_text) { normal = { textColor = Color.black } };
            }

            var top = Screen.height * Top;
            if (voice.MicrophoneIsOpen)
            {
                Draw(MicrophoneText(voice), voice.IsSending ? Color.red : Color.white, top);
                top += LineHeight;
            }

            foreach (var player in voice.WhoSpeaks)
            {
                Draw(player, PlayerColorSystem.Singleton.GetPlayerColor(player), top);
                top += LineHeight;
            }
        }

        private static string MicrophoneText(VoiceSystem voice)
        {
            var text = LocalizationContainer.VoiceText;
            if (voice.IsSending) return text.YouSpeak;
            if (!voice.HasFocus()) return text.InBackground;
            if (SettingsSystem.CurrentSettings.VoiceMode != VoiceMode.HoldKey) return text.MicrophoneOpen;
            if (_holdToTalk == null || _key != VoiceSystem.Key || _pattern != text.HoldToTalk)
            {
                _key = VoiceSystem.Key;
                _pattern = text.HoldToTalk;
                _holdToTalk = string.Format(_pattern, KeyNames.Of(_key));
            }

            return _holdToTalk;
        }

        private static void Draw(string text, Color color, float top)
        {
            var place = new Rect(Left, top, Width, LineHeight);
            GUI.Label(new Rect(place.position + Vector2.one, place.size), text, _shadow);
            _text.normal.textColor = color;
            GUI.Label(place, text, _text);
        }
    }
}
