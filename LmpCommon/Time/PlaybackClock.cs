using System;

namespace LmpCommon.Time
{
    /// <summary>
    /// Decides which moment of another player's game we show. It follows the messages of that player and not the game clocks: a game that
    /// does not keep up has a clock that is up to 3.5 s behind, and it would show the others that much later. We stay behind the newest
    /// message only as long as the next ones may need to arrive. The messages arrive on another thread.
    /// </summary>
    public sealed class PlaybackClock
    {
        private const double ShortestBuffer = 0.1, LongestBuffer = 1.5;
        private const double JumpForward = 0.5, JumpBack = 1;
        /// <summary>How fast the estimates forget, in seconds per second.</summary>
        private const double ForgetsAhead = 0.3, ForgetsLateness = 0.05;
        /// <summary>How much one message or frame counts in an average. A game can fall to half its speed within a moment.</summary>
        private const double MessageWeight = 0.1, FrameWeight = 0.2;
        private const int LateMessagesUntilReset = 5;

        private readonly object _lock = new object();
        private bool _started;
        private double _lastGameTime, _lastArrival, _lastFrame;
        /// <summary>Game time of the other player minus our time, from the messages that came through fastest.</summary>
        private double _ahead;
        /// <summary>Between two messages, in the time of the other game and in ours. A slow game has less than ours.</summary>
        private double _gameInterval, _interval;
        private double _lateness;
        private int _veryLate;
        /// <summary>Real time between two of our physics frames. It is more than KSP thinks when our game is slow.</summary>
        private double _frame = 0.02;

        /// <summary>The game time of the other player to show now, NaN before the first message.</summary>
        public double Shown { get; private set; } = double.NaN;

        private double Buffer => Math.Max(ShortestBuffer, Math.Min(LongestBuffer, 2 * _interval + _lateness + 0.02));

        /// <param name="gameTime">The time in the game of the sender.</param>
        /// <param name="now">Seconds of a clock of this computer that never jumps.</param>
        public void Received(double gameTime, double now)
        {
            lock (_lock)
            {
                var ahead = gameTime - now;
                if (!_started)
                {
                    _started = true;
                    _ahead = ahead;
                    _interval = _gameInterval = 0.05;
                }
                else
                {
                    var passed = Math.Max(0, now - _lastArrival);
                    var gap = gameTime - _lastGameTime;
                    if (gap >= 0 && gap < 1 && passed < 1)
                    {
                        _gameInterval += (gap - _gameInterval) * MessageWeight;
                        _interval += (passed - _interval) * MessageWeight;
                    }

                    // A pause, or a clock that was set back. One such message alone was only held up on the way.
                    _veryLate = _ahead - ahead > JumpBack ? _veryLate + 1 : 0;
                    if (ahead > _ahead || _veryLate >= LateMessagesUntilReset) _ahead = ahead;
                    else _ahead -= Math.Min(_ahead - ahead, (ForgetsAhead + Math.Max(0, 1 - Speed)) * passed);

                    _lateness = Math.Max(0, _lateness - ForgetsLateness * passed);
                    if (_ahead - ahead <= JumpBack) _lateness = Math.Max(_lateness, _ahead - ahead);
                }

                _lastGameTime = gameTime;
                _lastArrival = now;
            }
        }

        /// <summary>
        /// How fast the other game runs. KSP slows down when a computer does not keep up.
        /// </summary>
        private double Speed => Math.Min(1.5, _gameInterval / Math.Max(0.001, _interval));

        /// <summary>
        /// Goes one physics frame further, at the speed of the other game and up to four times faster to catch up. When that is not enough
        /// it jumps.
        /// </summary>
        public double Advance(double now)
        {
            lock (_lock)
            {
                if (!_started) return Shown;

                // KSP makes several physics frames at once and then none for a while, so only the average means something.
                _frame += (Math.Min(0.25, now - _lastFrame) - _frame) * FrameWeight;
                _lastFrame = now;

                var wanted = now + _ahead - Buffer;
                var off = wanted - Shown;
                if (double.IsNaN(Shown) || off > JumpForward || off < -JumpBack) Shown = wanted;
                else Shown += _frame * Math.Max(0.2 * Speed, Speed + Math.Max(-1, Math.Min(3, 4 * off)));
                return Shown;
            }
        }
    }
}
