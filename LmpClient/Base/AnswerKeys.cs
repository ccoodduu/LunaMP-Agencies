using LmpClient.Localization;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Base
{
    /// <summary>
    /// The keys that answer a question of another player. The player holds them, because both have another meaning now and then: Ctrl+Y in the editor, N
    /// with RCS, and what the player chose in KSP. Then the button does not name the key, and the mouse answers. Every kind of question has one of these. When
    /// several questions are open, the keys belong to the one on top.
    /// </summary>
    public class AnswerKeys
    {
        public const KeyCode Yes = KeyCode.Y, No = KeyCode.N;

        private const float HoldSeconds = 0.7f;

        private static readonly KeyCode[] Modifiers =
        {
            KeyCode.LeftControl, KeyCode.RightControl, KeyCode.LeftAlt, KeyCode.RightAlt, KeyCode.AltGr, KeyCode.LeftShift, KeyCode.RightShift, KeyCode.LeftCommand, KeyCode.RightCommand
        };

        /// <summary>The one on top is the first</summary>
        private static readonly List<AnswerKeys> Open = new List<AnswerKeys>();

        private readonly bool _isBehind;
        private string _question, _answered;
        private bool _yesWorks, _noWorks;
        private KeyCode _held;
        private float _heldFor;
        private int _readInFrame;

        /// <param name="isBehind">In a window of KSP, which is always behind those of LMP</param>
        public AnswerKeys(bool isBehind = false) => _isBehind = isBehind;

        public string WithYes(string answer) => With(answer, Yes, _yesWorks);

        public string WithNo(string answer) => With(answer, No, _noWorks);

        /// <summary>
        /// Called in every frame. Answers true or false when the player has held one of the keys. A key answers only one question.
        /// </summary>
        /// <param name="question">Null when there is none. Another question needs another name, or a key that is held for the last one would answer it</param>
        public bool? Read(string question)
        {
            _readInFrame = Time.frameCount;
            // A question of a system that stopped is over.
            Open.RemoveAll(other => other._readInFrame < Time.frameCount - 2);
            if (question != _question)
            {
                Open.Remove(this);
                _question = question;
                _held = KeyCode.None;
                // The number of a question can come again on another server.
                if (question == null) _answered = null;
            }

            // The answer takes a moment, and the question below it can have the keys already.
            var isOpen = question != null && question != _answered;
            if (isOpen && !Open.Contains(this)) Open.Insert(_isBehind ? Open.Count(other => !other._isBehind) : 0, this);

            var hasKeys = isOpen && Open[0] == this && !TextInput.IsTypingAnywhere;
            _yesWorks = hasKeys && !KspKeys.AreUsing(Yes);
            _noWorks = hasKeys && !KspKeys.AreUsing(No);
            if (!IsHeld()) return null;

            _answered = question;
            Open.Remove(this);
            _yesWorks = _noWorks = false;
            return _held == Yes;
        }

        private bool IsHeld()
        {
            var isAlone = !Modifiers.Any(Input.GetKey);
            if (_held != KeyCode.None && (!isAlone || !Input.GetKey(_held) || !(_held == Yes ? _yesWorks : _noWorks))) _held = KeyCode.None;
            if (_held != KeyCode.None)
            {
                _heldFor += Time.unscaledDeltaTime;
                return _heldFor >= HoldSeconds;
            }

            _heldFor = 0;
            if (!isAlone) return false;
            if (_yesWorks && Input.GetKeyDown(Yes)) _held = Yes;
            else if (_noWorks && Input.GetKeyDown(No)) _held = No;
            return false;
        }

        private string With(string answer, KeyCode key, bool works)
        {
            if (!works) return answer;
            return _held == key ? $"{answer} ({Mathf.Max(0, HoldSeconds - _heldFor):0.0} s)" : string.Format(LocalizationContainer.ScreenText.HoldToAnswer, answer, key);
        }
    }
}
