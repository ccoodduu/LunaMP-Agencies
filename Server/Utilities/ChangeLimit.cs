using System;
using System.Collections.Generic;

namespace Server.Utilities
{
    /// <summary>
    /// Lets every player make some changes at once, but only one per interval in the long run. Not for several threads at a time.
    /// </summary>
    public class ChangeLimit
    {
        private readonly TimeSpan _interval;
        private readonly TimeSpan _ahead;

        /// <summary>
        /// When the changes of each player would be done at one per interval
        /// </summary>
        private readonly Dictionary<string, DateTime> _doneAt = new Dictionary<string, DateTime>();

        public ChangeLimit(int atOnce, TimeSpan interval)
        {
            _interval = interval;
            _ahead = TimeSpan.FromTicks(interval.Ticks * (atOnce - 1));
        }

        public bool Allows(string player, DateTime now)
        {
            if (!_doneAt.TryGetValue(player, out var doneAt) || doneAt < now) doneAt = now;
            if (doneAt - now > _ahead) return false;

            _doneAt[player] = doneAt + _interval;
            return true;
        }
    }
}
