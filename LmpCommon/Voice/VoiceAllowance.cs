using System;

namespace LmpCommon.Voice
{
    /// <summary>
    /// What one player may send, so that nobody can flood the others. Somebody who speaks all the time needs about 3.5 KB per second.
    /// </summary>
    public class VoiceAllowance
    {
        public const int BytesPerSecond = 4500;

        /// <summary>
        /// The headers of a message: the ones of LMP, Lidgren, UDP and IP
        /// </summary>
        public const int BytesPerMessage = 60;

        private double _left = BytesPerSecond;
        private double _time;

        /// <param name="seconds">Of any clock that never goes back</param>
        public bool TryTake(int bytes, double seconds)
        {
            if (seconds > _time)
            {
                _left = Math.Min(BytesPerSecond, _left + (seconds - _time) * BytesPerSecond);
                _time = seconds;
            }

            if (_left < bytes + BytesPerMessage) return false;
            _left -= bytes + BytesPerMessage;
            return true;
        }
    }
}
