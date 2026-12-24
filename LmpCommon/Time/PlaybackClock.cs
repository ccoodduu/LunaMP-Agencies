using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Time
{
    /// <summary>
    /// Decides which moment of another player's game we show. It follows the messages of that player and not the game clocks: a game that
    /// does not keep up has a clock that is up to 3.5 s behind, and it would show the others that much later. We stay behind the newest
    /// message only as long as the next ones may need to arrive. There is one for each player, not for each vessel: a kerbal on a ladder
    /// has to be shown at the same moment as the craft with the ladder. The messages arrive on another thread.
    ///
    /// All its estimates are in the time of the other game, which goes slower than ours when that computer does not keep up. LMP then sets
    /// the clock of that game 3.5 s ahead now and then, and nothing moves in the time that it skips. So the playback does not follow the game
    /// time itself, but a progress without the skipped times.
    /// </summary>
    public sealed class PlaybackClock
    {
        private const double ShortestBuffer = 0.1, LongestBuffer = 1.5;
        /// <summary>In seconds per second. The buffer grows when the player gets a second craft, and nobody should see that.</summary>
        private const double BufferChange = 0.25;
        private const double JumpForward = 0.5, JumpBack = 1;
        /// <summary>LMP sets a clock when it is 3.5 s off. Less than this is a game that got faster.</summary>
        private const double SkipsFrom = 2;
        /// <summary>The players can run the time in the air 4 times faster, and LMP a game 20 % faster than that.</summary>
        private const double FastestGame = 5;
        /// <summary>How fast the estimates forget, in seconds per second.</summary>
        private const double Forgets = 0.3, ForgetsLateness = 0.05;
        /// <summary>How much one message or frame counts in an average. A game can fall to half its speed within a moment.</summary>
        private const double MessageWeight = 0.1, FrameWeight = 0.2;
        private const int LateMessagesUntilReset = 5;
        /// <summary>A vessel that sends nothing for so many seconds no longer counts.</summary>
        private const double Silence = 1;
        /// <summary>A craft that is slower than this, in m/s, looks the same at any moment, so nobody has to wait for its messages.</summary>
        private const double Still = 0.1;

        private sealed class Rhythm { internal double Since, LastArrival, LastProgress, Interval, Velocity; }

        private readonly object _lock = new object();
        private readonly Dictionary<Guid, Rhythm> _vessels = new Dictionary<Guid, Rhythm>();
        private bool _started;
        private double _lastArrival, _lastFrame;
        private double _newestProgress, _newestArrival;
        /// <summary>The progress of the other game when the last message arrived, from the messages that came through fastest.</summary>
        private double _theirProgress;
        /// <summary>How much game time was skipped, in the newest message and in what we show. Between them, from which progress on.</summary>
        private double _skipped, _skippedInShown;
        private readonly Queue<(double From, double Skipped)> _skips = new Queue<(double, double)>();
        /// <summary>How far the other game goes between two messages, and the time that takes. A slow game goes less far.</summary>
        private double _gameStep = 0.05, _realStep = 0.05;
        private double _lateness;
        private int _veryLate;
        private double _buffer;
        /// <summary>Real time between two of our physics frames. It is more than KSP thinks when our game is slow.</summary>
        private double _frame = 0.02;

        /// <summary>The progress to show now, NaN before the first message.</summary>
        public double Progress { get; private set; } = double.NaN;

        /// <summary>The game time of the other player at that progress.</summary>
        public double Shown => Progress + _skippedInShown;

        /// <param name="gameTime">The time in the game of the sender.</param>
        /// <param name="now">Seconds of a clock of this computer that never jumps.</param>
        /// <param name="velocity">How fast the vessel is, in m/s over the ground.</param>
        /// <returns>The progress at which this message is to be shown.</returns>
        public double Received(Guid vessel, double gameTime, double now, double velocity = 1)
        {
            lock (_lock)
            {
                var progress = gameTime - _skipped;
                if (!_vessels.TryGetValue(vessel, out var rhythm)) _vessels[vessel] = rhythm = new Rhythm { Since = now, LastProgress = progress, Interval = 0.05 };
                rhythm.LastArrival = now;
                rhythm.Velocity = velocity;

                // Until now another player may have had it, whose last messages are still under way.
                if (now - rhythm.Since < Silence && _vessels.Any(v => v.Value.Since < rhythm.Since)) return progress;

                if (!_started)
                {
                    _started = true;
                    _theirProgress = _newestProgress = progress;
                    _newestArrival = now;
                }
                else
                {
                    var passed = Math.Max(0, now - _lastArrival);
                    var expected = _theirProgress + passed * Speed;
                    if (progress > expected + SkipsFrom)
                    {
                        _skipped += progress - expected;
                        progress = expected;
                        _skips.Enqueue((progress, _skipped));
                    }

                    var gap = progress - rhythm.LastProgress;
                    if (gap >= 0 && gap < Silence) rhythm.Interval += (gap - rhythm.Interval) * MessageWeight;

                    // Several vessels are sent at the same moment, and only the first says how fast the game runs.
                    if (progress > _newestProgress || progress < _newestProgress - JumpBack)
                    {
                        if (progress > _newestProgress && progress - _newestProgress < 1 && now - _newestArrival < 1)
                        {
                            _gameStep += (progress - _newestProgress - _gameStep) * MessageWeight;
                            _realStep += (now - _newestArrival - _realStep) * MessageWeight;
                        }
                        _newestProgress = progress;
                        _newestArrival = now;
                    }

                    var late = _theirProgress + passed * Speed - progress;
                    // A pause, or a clock that was set back. One such message alone was only held up on the way.
                    _veryLate = late > JumpBack ? _veryLate + 1 : 0;
                    var wentBack = _veryLate >= LateMessagesUntilReset;
                    if (wentBack)
                    {
                        // What was skipped before that is not shown any more.
                        _skips.Clear();
                        _skippedInShown = _skipped;
                    }

                    if (late < 0 || wentBack) _theirProgress = progress;
                    else _theirProgress = progress + Math.Max(0, late - Forgets * passed);

                    _lateness = Math.Max(0, _lateness - ForgetsLateness * passed);
                    if (late <= JumpBack) _lateness = Math.Max(_lateness, late);
                }

                rhythm.LastProgress = progress;
                _lastArrival = now;
                return progress;
            }
        }

        /// <summary>
        /// How fast the other game runs. KSP slows down when a computer does not keep up.
        /// </summary>
        private double Speed => Math.Min(FastestGame, _gameStep / Math.Max(0.001, _realStep));

        /// <summary>
        /// The players let the time run faster or slower from now on. All games do that at the same moment, so there is no need to learn it
        /// from the messages.
        /// </summary>
        /// <param name="factor">4 when it goes from 1x to 4x.</param>
        public void RateChanged(double factor)
        {
            lock (_lock)
            {
                _gameStep *= factor;
                foreach (var vessel in _vessels.Values) vessel.Interval *= factor;
            }
        }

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
                var passed = Math.Min(0.25, now - _lastFrame);
                _frame += (passed - _frame) * FrameWeight;
                _lastFrame = now;

                var buffer = Math.Max(ShortestBuffer, Math.Min(LongestBuffer, SlowestInterval(now) + _gameStep + _lateness + 0.02));
                if (double.IsNaN(Progress)) _buffer = buffer;
                else _buffer += Math.Max(-BufferChange * passed, Math.Min(BufferChange * passed, buffer - _buffer));

                var wanted = _theirProgress + (now - _lastArrival) * Speed - _buffer;
                var off = wanted - Progress;
                if (double.IsNaN(Progress) || off > JumpForward || off < -JumpBack) Progress = wanted;
                else Progress += _frame * Math.Max(0.2 * Speed, Speed + Math.Max(-1, Math.Min(3, 4 * off)));

                while (_skips.Count > 0 && _skips.Peek().From <= Progress) _skippedInShown = _skips.Dequeue().Skipped;
                return Shown;
            }
        }

        private double SlowestInterval(double now)
        {
            foreach (var silent in _vessels.Where(v => now - v.Value.LastArrival > Silence).Select(v => v.Key).ToArray()) _vessels.Remove(silent);
            return _vessels.Values.Where(v => v.Velocity > Still).Select(v => v.Interval).DefaultIfEmpty(0).Max();
        }
    }
}
