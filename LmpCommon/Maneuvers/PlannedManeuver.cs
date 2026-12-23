using System;
using System.Globalization;
using System.Linq;

namespace LmpCommon.Maneuvers
{
    /// <summary>
    /// One node of a flight plan: when, and the burn relative to the orbit, as KSP keeps and saves it.
    /// </summary>
    public struct PlannedManeuver
    {
        public const string NodeName = "MANEUVER";
        public const string TimeName = "UT";
        public const string BurnName = "dV";

        /// <summary>
        /// Far more than anybody plans. The server drops a longer plan.
        /// </summary>
        public const int MaxCount = 50;

        public double Time;
        public double Radial;
        public double Normal;
        public double Prograde;

        public PlannedManeuver(double time, double radial, double normal, double prograde)
        {
            Time = time;
            Radial = radial;
            Normal = normal;
            Prograde = prograde;
        }

        public PlannedManeuver(string time, string burn)
        {
            var parts = burn.Split(',');
            Time = Parse(time);
            Radial = Parse(parts[0]);
            Normal = Parse(parts[1]);
            Prograde = Parse(parts[2]);
        }

        /// <summary>
        /// In meters per second
        /// </summary>
        public double Size => Math.Sqrt(Radial * Radial + Normal * Normal + Prograde * Prograde);

        public bool IsFinite => !double.IsNaN(Time + Size) && !double.IsInfinity(Time + Size);

        public static bool IsValid(PlannedManeuver[] plan) => plan.Length <= MaxCount && plan.All(m => m.IsFinite);

        public string TimeText => Text(Time);
        public string BurnText => $"{Text(Radial)},{Text(Normal)},{Text(Prograde)}";

        /// <summary>
        /// KSP rounds the time when it saves it, and that is no change.
        /// </summary>
        public static bool AreSame(PlannedManeuver[] one, PlannedManeuver[] other)
        {
            if (one.Length != other.Length) return false;
            for (var i = 0; i < one.Length; i++)
                if (!Same(one[i].Time, other[i].Time, 0.01) || !Same(one[i].Radial, other[i].Radial, 0.0001) ||
                    !Same(one[i].Normal, other[i].Normal, 0.0001) || !Same(one[i].Prograde, other[i].Prograde, 0.0001)) return false;
            return true;
        }

        private static bool Same(double one, double other, double tolerance) => Math.Abs(one - other) <= tolerance;
        private static string Text(double value) => value.ToString("G17", CultureInfo.InvariantCulture);
        private static double Parse(string text) => double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
