using UnityEngine;

namespace LmpClient.Base
{
    /// <summary>
    /// The keys that answer a question of another player. KSP uses Y for nothing, and N only moves a vessel with RCS, so nobody agrees to something
    /// by accident. Every question has one of these.
    /// </summary>
    public class AnswerKeys
    {
        public const KeyCode Yes = KeyCode.Y, No = KeyCode.N;

        /// <summary>A key that was meant for something else just when the question came is no answer</summary>
        private const float ReadingTime = 0.7f;

        private static int _usedInFrame = -1;
        private float? _askedAt;

        public static string WithYes(string answer) => $"{answer} ({Yes})";

        public static string WithNo(string answer) => $"{answer} ({No})";

        /// <summary>
        /// Called in every frame. Answers true or false when the player pressed one of the keys. A key answers only one question.
        /// </summary>
        public bool? Read(bool isAsked)
        {
            if (!isAsked)
            {
                _askedAt = null;
                return null;
            }

            if (_askedAt == null) _askedAt = Time.realtimeSinceStartup;
            if (Time.realtimeSinceStartup < _askedAt + ReadingTime || _usedInFrame == Time.frameCount || TextInput.IsTypingAnywhere) return null;

            var yes = Input.GetKeyDown(Yes);
            if (!yes && !Input.GetKeyDown(No)) return null;
            _usedInFrame = Time.frameCount;
            return yes;
        }
    }
}
