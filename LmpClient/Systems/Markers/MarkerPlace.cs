using LmpClient.Systems.Agency;
using LmpCommon.Markers;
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
            if (!MapView.MapIsEnabled || !PlanetariumCamera.Camera) return false;

            var camera = PlanetariumCamera.Camera.transform.position;
            var ground = BodyAt(PlanetariumCamera.Camera.ScreenPointToRay(screenPosition), out var body);
            var orbit = OrbitAt(screenPosition, out var reference);
            if (orbit != null && (ground == null || (orbit.Value - camera).sqrMagnitude < (ground.Value - camera).sqrMagnitude))
            {
                place = At(reference, orbit.Value, true);
                return true;
            }
            if (ground == null) return false;

            place = At(body, ground.Value, false);
            return true;
        }

        private static MarkerPlace At(CelestialBody body, Vector3 scaled, bool inSpace)
        {
            Vector3d world = ScaledSpace.ScaledToLocalSpace(scaled);
            var angles = body.GetLatitudeAndLongitude(world);
            return new MarkerPlace(body, angles.x, angles.y, inSpace ? body.GetAltitude(world) : body.TerrainAltitude(angles.x, angles.y), inSpace);
        }

        private static Vector3? BodyAt(Ray ray, out CelestialBody nearest)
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

                var hit = along - System.Math.Sqrt(radius * radius - beside);
                if (hit <= 0 || hit >= distance) continue;
                distance = hit;
                nearest = body;
            }
            return nearest ? ray.GetPoint((float)distance) : (Vector3?)null;
        }

        private static Vector3? OrbitAt(Vector3 screenPosition, out CelestialBody reference)
        {
            reference = null;
            Vector3? nearest = null;
            var distance = PixelsBesideOrbit;
            foreach (var renderer in Orbits())
            {
                if (!renderer.OrbitCast(screenPosition, out var hit, distance)) continue;
                distance = Vector2.Distance(hit.orbitScreenPoint, screenPosition);
                nearest = hit.orbitPoint;
                reference = renderer.driver.orbit.referenceBody;
            }
            return nearest;
        }

        private static IEnumerable<OrbitRendererBase> Orbits() => FlightGlobals.Vessels
            .Where(v => v && !v.LandedOrSplashed && VisibilityClient.CanSee(v)).Select(v => v.orbitDriver)
            .Concat(FlightGlobals.Bodies.Select(b => b.orbitDriver)).Where(d => d && d.Renderer && d.Renderer.isActive).Select(d => d.Renderer);
    }
}
