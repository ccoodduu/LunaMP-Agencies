namespace LmpCommon.Time
{
    /// <summary>
    /// Decides whether a computer is too slow for faster physics. One hitch does not count, because the game runs a bit faster
    /// until it is on the plan again.
    /// </summary>
    public class LagWatch
    {
        public const double MaxSecondsBehind = 1;
        private const double SecondsBetweenLooks = 1;
        private const double SecondsAfterAnswer = 3;
        /// <summary>A game that makes up for less than this per second does not catch up. It is multiplied by the rate.</summary>
        private const double LeastGain = 0.1;

        private double _next;
        private double _lastBehind;
        private double _skipped;
        private int _timesBehind;

        /// <summary>
        /// The clock of the game was set forward by this much, so it is no longer behind although it was too slow.
        /// </summary>
        public void Skipped(double seconds) => _skipped += seconds;

        /// <summary>
        /// Call this all the time. True when the game was behind twice in a row and did not catch up.
        /// </summary>
        /// <param name="rate">How many times faster than usual time runs</param>
        /// <param name="behind">Seconds of game time behind the plan</param>
        /// <param name="now">Real time in seconds</param>
        public bool IsTooSlow(double rate, double behind, double now)
        {
            if (rate <= 1)
            {
                _skipped = _lastBehind = _timesBehind = 0;
                return false;
            }
            if (now < _next) return false;
            _next = now + SecondsBetweenLooks;
            var lost = behind + _skipped;
            _timesBehind = lost > MaxSecondsBehind && lost > _lastBehind - LeastGain * rate ? _timesBehind + 1 : 0;
            _lastBehind = behind;
            _skipped = 0;
            if (_timesBehind < 2) return false;
            _timesBehind = 0;
            _next = now + SecondsAfterAnswer;
            return true;
        }
    }
}
