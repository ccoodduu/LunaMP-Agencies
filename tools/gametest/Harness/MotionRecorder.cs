using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// Where vessels are in every physics frame, with the clock of the computer. Both games run on one computer, so the difference
    /// is how late the other player sees them.
    /// </summary>
    internal static class MotionRecorder
    {
        private static readonly List<double[]> Places = new List<double[]>();
        private static Guid[] _vessels = new Guid[0];

        private static Guid[] _cruising = new Guid[0];
        private static float _speed;
        private static double _altitude;

        public static double Now => (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;

        public static object Track(string[] args)
        {
            Places.Clear();
            _vessels = args.Select(a => new Guid(a)).ToArray();
            return null;
        }

        /// <summary>
        /// Time, and then latitude, longitude and altitude of each vessel.
        /// </summary>
        public static object Tracked() => Places;

        /// <summary>
        /// Lets vessels fly level to the east at this speed, whatever their engines and the air do. Without vessels they are free again.
        /// </summary>
        public static object Cruise(string[] args)
        {
            _speed = args.Length > 0 ? float.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture) : 0;
            _cruising = args.Skip(1).Select(a => new Guid(a)).ToArray();
            // The air would tear a rocket apart that flies sideways.
            CheatOptions.UnbreakableJoints = CheatOptions.IgnoreMaxTemperature = _cruising.Length > 0;
            if (_cruising.Length > 0) _altitude = FlightGlobals.FindVessel(_cruising[0]).altitude;
            return FlightGlobals.GetHomeBody().directRotAngle;
        }

        /// <summary>
        /// After the physics of a frame. Before it KSP may still take a part of the velocity off every vessel, to move the world instead.
        /// </summary>
        public static void Steer()
        {
            var lead = HighLogic.LoadedSceneIsFlight && _cruising.Length > 0 ? FlightGlobals.FindVessel(_cruising[0]) : null;
            if (!lead) return;
            var east = Vector3.ProjectOnPlane(lead.mainBody.getRFrmVel(lead.transform.position), lead.upAxis).normalized;
            Vector3d velocity = east * _speed + (Vector3)lead.upAxis * (float)(_altitude - lead.altitude);
            foreach (var vessel in _cruising.Select(FlightGlobals.FindVessel).Where(v => v && !v.packed))
            {
                vessel.IgnoreGForces(5);
                vessel.SetWorldVelocity(velocity - Krakensbane.GetFrameVelocity());
                foreach (var part in vessel.parts.Where(p => p.Rigidbody)) part.Rigidbody.angularVelocity = Vector3.zero;
            }
        }

        public static void Record()
        {
            if (!HighLogic.LoadedSceneIsFlight) return;
            var vessels = _vessels.Select(FlightGlobals.FindVessel).ToArray();
            if (vessels.Length == 0 || vessels.Any(v => !v || !v.loaded)) return;

            var row = new List<double> { Now };
            foreach (var vessel in vessels)
            {
                // Not vessel.latitude: LMP sets that itself, and KSP only does so for some vessels.
                vessel.mainBody.GetLatLonAlt(vessel.transform.position, out var latitude, out var longitude, out var altitude);
                row.AddRange(new[] { latitude, longitude, altitude });
            }
            Places.Add(row.ToArray());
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
