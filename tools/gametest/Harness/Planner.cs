using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LmpTestHarness
{
    /// <summary>
    /// Plans a way on the map as a player does: one maneuver on the own orbit, only with the green handle, moved along the orbit until the way fits.
    /// </summary>
    internal static class Planner
    {
        /// <summary>
        /// planway &lt;body&gt; &lt;periapsis there in km&gt; &lt;m/s from&gt; &lt;to&gt;: leaves the best maneuver on the orbit, and answers what it does
        /// </summary>
        public static object Plan(string[] args)
        {
            var ship = FlightGlobals.ActiveVessel;
            var body = FlightGlobals.Bodies.First(b => b.name == args[0]);
            double wanted = Number(args[1]) * 1000, least = Number(args[2]), most = Number(args[3]), period = ship.orbit.period, now = Planetarium.GetUniversalTime() + 180;
            foreach (var old in ship.patchedConicSolver.maneuverNodes.ToArray()) old.RemoveSelf();
            var node = ship.patchedConicSolver.AddManeuverNode(now);

            double Miss(double time, double speed)
            {
                node.UT = time;
                node.DeltaV = new Vector3d(0, 0, speed);
                ship.patchedConicSolver.UpdateFlightPlan();
                return There(node, body) is Orbit there ? Math.Abs(there.PeA - wanted) : double.MaxValue;
            }

            var best = new[] { double.MaxValue, 0, 0 };
            void Search(double from, double to, double slowest, double fastest, int steps)
            {
                for (var i = 0; i <= steps; i++)
                    for (var j = 0; j <= 8; j++)
                    {
                        double time = from + (to - from) * i / steps, speed = slowest + (fastest - slowest) * j / 8;
                        var miss = Miss(time, speed);
                        if (miss < best[0]) best = new[] { miss, time, speed };
                    }
            }

            Search(now, now + period, least, most, 90);
            if (best[0] == double.MaxValue) throw new InvalidOperationException($"No way to {body.name} found");
            for (double width = period / 90, range = (most - least) / 8; width > 0.05; width /= 4, range /= 4)
                Search(best[1] - width, best[1] + width, best[2] - range, best[2] + range, 8);
            Miss(best[1], best[2]);
            return new Dictionary<string, object>
            {
                ["speed"] = Math.Round(best[2], 1), ["in"] = Math.Round(best[1] - Planetarium.GetUniversalTime()), ["at"] = best[1], ["pe"] = Math.Round(There(node, body).PeA / 1000, 1),
                ["arrives"] = There(node, body).UTsoi, ["peAt"] = There(node, body).StartUT + There(node, body).timeToPe,
            };
        }

        /// <summary>
        /// The part of the way that is around that body
        /// </summary>
        private static Orbit There(ManeuverNode node, CelestialBody body)
        {
            var patch = node.nextPatch;
            for (var i = 0; i < 4 && patch != null && patch.activePatch; i++, patch = patch.nextPatch)
                if (patch.referenceBody == body) return patch;
            return null;
        }

        private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);
    }
}
