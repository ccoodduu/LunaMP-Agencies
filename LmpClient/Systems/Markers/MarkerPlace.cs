using LmpClient.Systems.Agency;
using LmpClient.Systems.VesselFlightPlanSys;
using LmpClient.Utilities;
using LmpCommon.Markers;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.Markers
{
    /// <summary>
    /// Between a marker and a place in the game
    /// </summary>
    public struct MarkerPlace
    {
        private const float PixelsBesideOrbit = 8;
        private const int OrbitSamples = 180;

        private readonly CelestialBody _body;
        private readonly double _latitude;
        private readonly double _longitude;
        private readonly double _altitude;
        private readonly bool _inSpace;

        public MarkerPlace(CelestialBody body, double latitude, double longitude, double altitude, bool inSpace)
        {
            _body = body;
            _latitude = latitude;
            _longitude = longitude;
            _altitude = altitude;
            _inSpace = inSpace;
        }

        public void WriteTo(SharedMarker marker)
        {
            marker.Body = _body.bodyName;
            marker.Latitude = _latitude;
            marker.Longitude = SharedMarker.LongitudeToKeep(_longitude, _body.rotationAngle, _inSpace);
            marker.Altitude = _altitude;
            marker.InSpace = _inSpace;
        }

        /// <summary>
        /// Null when this game does not have the body, which may belong to a mod
        /// </summary>
        public static CelestialBody BodyOf(SharedMarker marker) => FlightGlobals.Bodies.FirstOrDefault(b => b.bodyName == marker.Body);

        public static Vector3d PositionOf(SharedMarker marker, CelestialBody body) =>
            body.GetWorldSurfacePosition(marker.Latitude, marker.LongitudeAt(body.rotationAngle), marker.Altitude);

        /// <summary>
        /// The planet or orbit at a point of the map, whichever is in front
        /// </summary>
        public static bool TryFindOnMap(Vector3 screenPosition, out MarkerPlace place)
        {
            place = default;
            if (!MapScreen.IsOpen || !PlanetariumCamera.Camera) return false;

            Vector3d camera = PlanetariumCamera.Camera.transform.position;
            var ground = BodyAt(PlanetariumCamera.Camera.ScreenPointToRay(screenPosition), out var body);
            var orbit = OrbitAt(screenPosition, out var reference);
            if (orbit != null && (ground == null || (orbit.Value - camera).sqrMagnitude < (ground.Value - camera).sqrMagnitude))
            {
                place = At(reference, ScaledSpace.ScaledToLocalSpace(orbit.Value), true);
                return true;
            }
            if (ground == null) return false;

            place = At(body, ScaledSpace.ScaledToLocalSpace(ground.Value), false);
            return true;
        }

        private static MarkerPlace At(CelestialBody body, Vector3d world, bool inSpace)
        {
            var angles = body.GetLatitudeAndLongitude(world);
            return new MarkerPlace(body, angles.x, angles.y, inSpace ? body.GetAltitude(world) : body.TerrainAltitude(angles.x, angles.y), inSpace);
        }

        private static Vector3d? BodyAt(Ray ray, out CelestialBody nearest)
        {
            nearest = null;
            var distance = double.MaxValue;
            foreach (var body in FlightGlobals.Bodies)
            {
                Vector3d center = ScaledSpace.LocalToScaledSpace(body.position);
                var radius = body.Radius * ScaledSpace.InverseScaleFactor;
                var toCenter = center - ray.origin;
                var along = Vector3d.Dot(toCenter, ray.direction);
                var beside = toCenter.sqrMagnitude - along * along;
                if (along < 0 || beside > radius * radius) continue;

                var hit = along - Math.Sqrt(radius * radius - beside);
                if (hit <= 0 || hit >= distance) continue;
                distance = hit;
                nearest = body;
            }
            return nearest ? ray.origin + (Vector3d)ray.direction * distance : (Vector3d?)null;
        }

        /// <summary>
        /// The orbit whose line is closest to the click. KSP has a test for that, but only for lines that it draws itself, and for the mouse.
        /// </summary>
        private static Vector3d? OrbitAt(Vector3 click, out CelestialBody reference)
        {
            reference = null;
            Vector3d? nearest = null;
            var distance = PixelsBesideOrbit;
            foreach (var orbit in Orbits())
            {
                var pixels = FindNearest(orbit, click, out var place);
                if (pixels >= distance) continue;
                distance = pixels;
                nearest = place;
                reference = orbit.referenceBody;
            }
            return nearest;
        }

        private static float FindNearest(Orbit orbit, Vector3 click, out Vector3d nearest)
        {
            var end = orbit.eccentricity < 1 ? Math.PI : Math.Acos(-1 / orbit.eccentricity) * 0.99;
            var step = 2 * end / OrbitSamples;
            var best = Enumerable.Range(0, OrbitSamples + 1).Select(i => i * step - end).OrderBy(angle => PixelsTo(orbit, angle, click, out _)).First();
            var distance = PixelsTo(orbit, best, click, out nearest);
            for (; step > 1e-6; step /= 2)
                foreach (var angle in new[] { best - step, best + step })
                {
                    var pixels = PixelsTo(orbit, angle, click, out var place);
                    if (pixels >= distance) continue;
                    distance = pixels;
                    best = angle;
                    nearest = place;
                }
            return distance;
        }

        private static float PixelsTo(Orbit orbit, double trueAnomaly, Vector3 click, out Vector3d place)
        {
            place = ScaledSpace.LocalToScaledSpace(orbit.getPositionFromTrueAnomaly(trueAnomaly));
            var screen = PlanetariumCamera.Camera.WorldToScreenPoint(place);
            return screen.z <= 0 ? float.MaxValue : Vector2.Distance(screen, click);
        }

        private static IEnumerable<Orbit> Orbits() => FlightGlobals.Vessels
            .Where(v => v && v.orbitDriver && !v.LandedOrSplashed && VisibilityClient.CanSee(v) && MapViewFiltering.CheckAgainstFilter(v))
            .SelectMany(v => v.PatchedConicsAttached && v.patchedConicSolver ? v.patchedConicSolver.flightPlan.Skip(1).Concat(new[] { v.orbit }) : new[] { v.orbit })
            .Concat(VesselFlightPlanSystem.Singleton.OnMap.Values.SelectMany(p => p.Paths))
            .Concat(FlightGlobals.Bodies.Where(b => b.orbitDriver).Select(b => b.orbitDriver.orbit));
    }
}
