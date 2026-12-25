using System;
using System.Collections.Generic;

namespace LmpCommon.Time
{
    /// <summary>
    /// From <see cref="Start"/> on the server clock the universal time is <see cref="Time"/> and runs at <see cref="Rate"/>,
    /// but not past <see cref="Target"/>: from there it runs at normal speed. All in seconds. Before the start it ran at 1.
    /// </summary>
    public struct ClockSegment
    {
        public double Start;
        public double Time;
        public double Rate;
        /// <summary>0 when there is no target</summary>
        public double Target;
        /// <summary>The games simulate the vessels faster, instead of moving them along their orbits</summary>
        public bool Physics;

        public double TimeAt(double clock)
        {
            var passed = clock - Start;
            if (passed <= 0) return Time + passed;
            if (!ReachesTarget) return Time + passed * Rate;
            var toTarget = (Target - Time) / Rate;
            return passed < toTarget ? Time + passed * Rate : Target + passed - toTarget;
        }

        public double RateAt(double clock) =>
            clock < Start || ReachesTarget && clock - Start >= (Target - Time) / Rate ? 1 : Rate;

        private bool ReachesTarget => Target > Time && Rate > 1;
    }

    /// <summary>
    /// The time that all players share. A new segment takes over when its start has come.
    /// </summary>
    public class ClockPlan
    {
        private readonly List<ClockSegment> _segments = new List<ClockSegment>();

        public ClockPlan(ClockSegment segment) => _segments.Add(segment);

        /// <summary>Normal speed, at a fixed difference to the server clock</summary>
        public ClockPlan(double difference) : this(new ClockSegment { Time = difference, Rate = 1 }) { }

        public ClockSegment Latest => _segments[_segments.Count - 1];

        public void Add(ClockSegment segment, double clock)
        {
            _segments.RemoveRange(0, RunningAt(clock));
            _segments.RemoveAll(s => s.Start >= segment.Start);
            _segments.Add(segment);
        }

        public double TimeAt(double clock) => At(clock).TimeAt(clock);

        public double RateAt(double clock) => At(clock).RateAt(clock);

        public bool IsPhysicsAt(double clock) => At(clock).Physics;

        private ClockSegment At(double clock) => _segments[RunningAt(clock)];

        /// <summary>Asked several times in every frame, so it makes no garbage.</summary>
        private int RunningAt(double clock)
        {
            var i = _segments.Count - 1;
            while (i > 0 && _segments[i].Start > clock) i--;
            return i;
        }
    }
}
