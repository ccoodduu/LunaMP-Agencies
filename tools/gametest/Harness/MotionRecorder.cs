using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// Where a vessel is in every physics frame, with the clock of the computer. Both games run on one computer, so the difference
    /// is how late the other player sees it.
    /// </summary>
    internal static class MotionRecorder
    {
        private static readonly List<double[]> Places = new List<double[]>();
        private static Guid _vessel;

        public static double Now => (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;

        public static object Track(string[] args)
        {
            Places.Clear();
            _vessel = args.Length > 0 ? new Guid(args[0]) : Guid.Empty;
            return null;
        }

        public static object Tracked() => Places;

        public static void Record()
        {
            if (_vessel == Guid.Empty || !HighLogic.LoadedSceneIsFlight) return;
            var vessel = FlightGlobals.FindVessel(_vessel);
            if (!vessel || !vessel.loaded) return;

            // Not vessel.latitude: LMP sets that itself, and KSP only does so for some vessels.
            vessel.mainBody.GetLatLonAlt(vessel.transform.position, out var latitude, out var longitude, out _);
            Places.Add(new[] { Now, latitude, longitude });
        }

        /// <summary>
        /// Stops the game for a moment, as when it loads something large.
        /// </summary>
        public static object Freeze(string[] args)
        {
            Thread.Sleep((int)(1000 * float.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture)));
            return null;
        }
    }
}
