using System;

namespace LmpCommon.Aboard
{
    /// <summary>
    /// A player asks the pilot for the controls. Without an answer the player gets them, but not from a pilot who is flying.
    /// </summary>
    public static class ControlRequest
    {
        public const float AnswerTime = 30;
        public const float IdleTime = 60;

        public static int SecondsLeft(float askedAt, float now) => (int)Math.Ceiling(Math.Max(0, askedAt + AnswerTime - now));

        /// <summary>
        /// Whether the player gets the controls at the end, when the pilot touches nothing from now on
        /// </summary>
        public static bool SucceedsWithoutAnswer(float askedAt, float touchedAt) => askedAt + AnswerTime >= touchedAt + IdleTime;
    }
}
