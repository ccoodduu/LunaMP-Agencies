using LmpCommon.Agency;
using System;

namespace LmpClient.Systems.ShareProgress
{
    /// <summary>
    /// Funds, science or reputation in this game. KSP only says the new value, and reads it from the saved game in every scene, which can be
    /// older than what the server said last. See docs/design/shared-funds.md.
    /// </summary>
    public class SharedCurrency
    {
        private SharedTotal _agency = new SharedTotal();
        private double _shown;

        public void Reset() => _agency = new SharedTotal();

        /// <summary>
        /// KSP has read the value from the saved game. Answers which one it should have
        /// </summary>
        /// <param name="lowest">What KSP allows. Below it the next change would count from there</param>
        public double Loaded(double saved, bool isShared, double lowest) =>
            _shown = isShared && _agency.IsKnown ? Math.Max(lowest, _agency.Value) : saved;

        /// <summary>
        /// Call it for every new value, also for those that are not sent. Answers how much came in addition
        /// </summary>
        public double ChangedTo(double value)
        {
            var change = value - _shown;
            _shown = value;
            return change;
        }

        /// <summary>The change goes to the server</summary>
        public void Sent(double change) => _agency.Change(change);

        /// <summary>The server has said the total, with so many of our changes in it. Answers what to show</summary>
        public double Answered(double total, int counted)
        {
            _agency.Answer(total, counted);
            return _agency.Value;
        }
    }
}
