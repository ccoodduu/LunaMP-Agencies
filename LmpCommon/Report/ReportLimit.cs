using System;
using System.Collections.Generic;

namespace LmpCommon.Report
{
    /// <summary>
    /// How often players may ask for a report, all together: each one makes every game send its log.
    /// </summary>
    public class ReportLimit
    {
        private const double Hour = 3600;

        private readonly Queue<double> _lastHour = new Queue<double>();
        private double _nextFrom;

        /// <summary>
        /// Until the next one is possible, zero when it is now
        /// </summary>
        /// <param name="now">In seconds, of any clock that never goes back</param>
        public double SecondsToWait(double now)
        {
            while (_lastHour.Count > 0 && now - _lastHour.Peek() >= Hour) _lastHour.Dequeue();
            var free = _lastHour.Count < ReportRules.ReportsPerHour ? _nextFrom : Math.Max(_nextFrom, _lastHour.Peek() + Hour);
            return Math.Max(0, free - now);
        }

        public void Begins(double now)
        {
            _lastHour.Enqueue(now);
            _nextFrom = now + ReportRules.SecondsBetweenReports;
        }
    }
}
