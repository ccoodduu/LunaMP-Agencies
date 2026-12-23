using System.Linq;

namespace LmpCommon.Logbook
{
    /// <summary>
    /// A record is the first time that somebody passes one of these steps. Without steps a rising rocket breaks one every moment.
    /// </summary>
    public static class MissionRecords
    {
        public const string Body = "Kerbin";
        /// <summary>No engine reaches this. A broken vessel does</summary>
        public const double ImpossibleSpeed = 20000;

        public static readonly int[] HeightsKm = { 10, 70, 250, 1000, 10000 };
        public static readonly int[] SpeedsMs = { 340, 1000, 2200, 3200, 5000 };

        /// <summary>
        /// The highest step that the value passed, or 0 when it is not above the best one so far.
        /// </summary>
        public static int NewStep(int[] steps, int best, double value)
        {
            var step = steps.LastOrDefault(s => value >= s);
            return step > best ? step : 0;
        }
    }
}
