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

        /// <summary>For players who joined, or whose game loaded the kerbal, after the last change.</summary>
        public static readonly TimeSpan RepeatInterval = TimeSpan.FromSeconds(3);

        private string _state;
        private double _enteredAt;
        private EvaPose _pose;
        private bool _hasSent;
        private EvaLook _sent;
        private DateTime _sentAt;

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
        public bool ShouldSend(in EvaLook look, DateTime now)
        {
            var elapsed = now - _sentAt;
            if (_hasSent && (elapsed < ShortestInterval || look.Equals(_sent) && elapsed < RepeatInterval)) return false;

            _hasSent = true;
            _sent = look;
            _sentAt = now;
            return true;
        }
    }
}
