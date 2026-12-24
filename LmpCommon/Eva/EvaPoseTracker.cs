using System;

namespace LmpCommon.Eva
{
    /// <summary>
    /// Follows one of our own kerbals: keeps the pose KSP picked when the kerbal entered its state, and says when to send.
    /// </summary>
    public sealed class EvaPoseTracker
    {
        /// <summary>Fast enough for a jump (0.2 s), and never more messages than positions.</summary>
        public static readonly TimeSpan ShortestInterval = TimeSpan.FromMilliseconds(50);

        /// <summary>
        /// The message may get lost, and then the others would see a pose that is over. Waiting for a reliable message to be sent again
        /// takes more than a second on a slow connection, and it holds up those after it.
        /// </summary>
        private static readonly TimeSpan[] RepeatsAfterChange = { TimeSpan.FromSeconds(0.1), TimeSpan.FromSeconds(0.3), TimeSpan.FromSeconds(1) };

        /// <summary>For players who joined, or whose game loaded the kerbal, after the last change.</summary>
        public static readonly TimeSpan RepeatInterval = TimeSpan.FromSeconds(3);

        private string _state;
        private double _enteredAt;
        private EvaPose _pose;
        private bool _hasSent;
        private EvaLook _sent;
        private DateTime _sentAt;
        private DateTime _changedAt;
        private int _repeats;

        /// <summary>
        /// The time in the game when the look became what it is. A repeat has it too, so one that arrives instead of the first is not late.
        /// </summary>
        public double GameTime { get; private set; }

        public EvaPose Next(string state, double enteredAt, in EvaMotion motion)
        {
            // The low gravity walk alternates between a step on the ground and a flight, but it is one animation.
            if (state == "Low G Bound (floating)" && _state != null && _state.StartsWith("Low G Bound"))
                return _pose;

            if (state != _state || enteredAt != _enteredAt || EvaPoses.FollowsKeys(state))
                _pose = EvaPoses.FromState(state, motion);
            _state = state;
            _enteredAt = enteredAt;
            return _pose;
        }

        /// <summary>
        /// Returns true when the look has to be sent now, and remembers it as sent.
        /// </summary>
        public bool ShouldSend(in EvaLook look, DateTime now, double gameTime)
        {
            // The clock of our game was set back. The others would wait for that time.
            if (gameTime < GameTime) GameTime = gameTime;
            if (_hasSent && now - _sentAt < ShortestInterval) return false;

            if (!_hasSent || !look.Equals(_sent))
            {
                _hasSent = true;
                _sent = look;
                _changedAt = now;
                GameTime = gameTime;
                _repeats = 0;
            }
            else if (now < (_repeats < RepeatsAfterChange.Length ? _changedAt + RepeatsAfterChange[_repeats] : _sentAt + RepeatInterval))
            {
                return false;
            }
            else
            {
                _repeats++;
            }

            _sentAt = now;
            return true;
        }
    }
}
