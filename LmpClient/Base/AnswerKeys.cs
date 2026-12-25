using System.Collections.Generic;
using UnityEngine;

namespace LmpClient.Base
{
    /// <summary>
    /// The keys that answer a question of another player. KSP uses Y for nothing, and N only moves a vessel with RCS, so nobody agrees to something
    /// by accident. Every kind of question has one of these. When several wait, the keys belong to the first one, and only that one shows them.
    /// </summary>
    public class AnswerKeys
    {
        public const KeyCode Yes = KeyCode.Y, No = KeyCode.N;

        /// <summary>A key that was meant for something else just when the question came is no answer</summary>
        private const float ReadingTime = 0.7f;

        private static readonly List<AnswerKeys> Waiting = new List<AnswerKeys>();
        private static AnswerKeys _first;
        private static float _firstSince;

        private readonly bool _isUrgent;
        private int _readInFrame;

        /// <param name="isUrgent">Comes before the others, because it ends by itself when nobody answers</param>
        public AnswerKeys(bool isUrgent = false) => _isUrgent = isUrgent;

        private bool AreMine => Waiting.Count > 0 && Waiting[0] == this;

        public string WithYes(string answer) => AreMine ? $"{answer} ({Yes})" : answer;

        public string WithNo(string answer) => AreMine ? $"{answer} ({No})" : answer;

        /// <summary>
        /// Called in every frame. Answers true or false when the player pressed one of the keys. A key answers only one question.
        /// </summary>
        public bool? Read(bool isAsked)
        {
            _readInFrame = Time.frameCount;
            // A question of a system that stopped is over.
            Waiting.RemoveAll(other => other._readInFrame < Time.frameCount - 2);
            if (!isAsked) Waiting.Remove(this);
            else if (!Waiting.Contains(this)) Waiting.Insert(_isUrgent ? 0 : Waiting.Count, this);

            if (!AreMine)
            {
                if (_first == this) _first = null;
                return null;
            }

            if (_first != this) _firstSince = Time.realtimeSinceStartup;
            _first = this;
            if (Time.realtimeSinceStartup < _firstSince + ReadingTime || TextInput.IsTypingAnywhere) return null;

            var yes = Input.GetKeyDown(Yes);
            if (!yes && !Input.GetKeyDown(No)) return null;
            // The next question gets the keys, and time to be read. The answer to this one takes a moment.
            Waiting.Remove(this);
            _first = null;
            return yes;
        }
    }
}
