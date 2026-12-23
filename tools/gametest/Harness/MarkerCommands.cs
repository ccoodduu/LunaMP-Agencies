using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FinePrint;
using HarmonyLib;
using LmpClient.Systems.Markers;
using LmpCommon.Markers;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// The common markers, as the buttons and clicks of the window use them.
    /// </summary>
    internal static class MarkerCommands
    {
        private static MarkerSystem Markers => MarkerSystem.Singleton;

        public static object Marker(string[] args)
        {
            switch (args[0])
            {
                case "own": Markers.MarkOwnPlace(args[1], bool.Parse(args[2])); break;
                case "ground": return ClickGround(args[1], double.Parse(args[2], CultureInfo.InvariantCulture));
                case "orbit": return ClickOrbit(args[1], double.Parse(args[2], CultureInfo.InvariantCulture));
                case "change": Markers.Change(Find(args[1]), args[2], bool.Parse(args[3])); break;
                case "remove": Markers.Remove(Find(args[1])); break;
                case "navigate": Markers.Navigate(Find(args[1])); break;
                case "look": LookAt(Find(args[1])); break;
            }

            return null;
        }

        public static object State() => Markers.Markers.ToDictionary(m => m.Text, Describe);

        private static SharedMarker Find(string text) => Markers.Markers.First(m => m.Text == text);

        private static object Describe(SharedMarker marker)
        {
            var body = MarkerPlace.BodyOf(marker);
            var position = MarkerPlace.PositionOf(marker, body);
            var waypoint = WaypointManager.Instance() == null ? null : WaypointManager.Instance().Waypoints.FirstOrDefault(w => w.navigationId == marker.Id);
            var onScreen = MarkerLabels.TryGetLabel(marker, out var label, out var place);
            return new Dictionary<string, object>
            {
                ["player"] = marker.Player,
                ["changedBy"] = marker.ChangedBy,
                ["onlyAgency"] = marker.AgencyId != Guid.Empty,
                ["body"] = marker.Body,
                ["inSpace"] = marker.InSpace,
                ["lat"] = marker.Latitude,
                ["lon"] = marker.LongitudeAt(body.rotationAngle),
                ["alt"] = body.GetAltitude(position),
                ["distance"] = MarkerLabels.TryGetDistance(marker, out var distance) ? distance : (double?)null,
                ["label"] = onScreen ? label : null,
                ["labelAt"] = onScreen ? new[] { place.x / Screen.width, place.y / Screen.height } : null,
                ["caption"] = waypoint == null ? null : Caption(waypoint),
                // KSP calculates it from the terrain, or takes it from us
                ["waypointOffBy"] = waypoint == null ? (double?)null : (ScaledSpace.ScaledToLocalSpace(waypoint.worldPosition) - position).magnitude,
                ["navigating"] = Markers.IsNavigating(marker),
                ["orbitOffBy"] = OrbitOffBy(position),
            };
        }

        private static double _orbitTime;

        /// <summary>
        /// How far the marker is from the place where the active vessel passes at the time of the click on the orbit
        /// </summary>
        private static double? OrbitOffBy(Vector3d position) => _orbitTime > 0 && HighLogic.LoadedSceneIsFlight
            ? (FlightGlobals.ActiveVessel.orbit.getPositionAtUT(_orbitTime) - position).magnitude : (double?)null;

        private static string Caption(Waypoint waypoint)
        {
            waypoint.node.OnPointerEnter(null);
            waypoint.node.NodeUpdate();
            var text = Traverse.Create(waypoint.node).Field("textCaption").Property("text").GetValue<string>();
            waypoint.node.OnPointerExit(null);
            return text;
        }

        /// <summary>
        /// Clicks on the map at a place of Kerbin, the given degrees north of the one below the camera. Returns the place.
        /// </summary>
        private static object ClickGround(string text, double north)
        {
            var body = Planetarium.fetch.Home;
            Vector3d camera = ScaledSpace.ScaledToLocalSpace(PlanetariumCamera.Camera.transform.position);
            var below = body.GetLatitudeAndLongitude(camera);
            double latitude = below.x + north, longitude = below.y;
            Click(text, body.GetWorldSurfacePosition(latitude, longitude, Math.Max(0, body.TerrainAltitude(latitude, longitude))));
            return new[] { latitude, longitude };
        }

        /// <summary>
        /// Clicks on the orbit of the own vessel where it will be after the given seconds.
        /// </summary>
        private static object ClickOrbit(string text, double seconds)
        {
            _orbitTime = Planetarium.GetUniversalTime() + seconds;
            var place = FlightGlobals.ActiveVessel.orbit.getPositionAtUT(_orbitTime);
            Click(text, place);
            return FlightGlobals.ActiveVessel.mainBody.GetAltitude(place);
        }

        private static void Click(string text, Vector3d world)
        {
            var screen = PlanetariumCamera.Camera.WorldToScreenPoint(ScaledSpace.LocalToScaledSpace(world));
            if (screen.z <= 0 || !Markers.MarkOnMap(screen, text, false)) throw new InvalidOperationException($"nothing at {screen}");
        }

        /// <summary>
        /// Puts the camera behind the vessel, so that the marker is on the screen.
        /// </summary>
        private static void LookAt(SharedMarker marker)
        {
            var vessel = FlightGlobals.ActiveVessel;
            var way = ((Vector3)(MarkerPlace.PositionOf(marker, vessel.mainBody) - vessel.GetWorldPos3D())).normalized;
            FlightCamera.fetch.SetCamCoordsFromPosition((Vector3)vessel.GetWorldPos3D() - way * 20 + (Vector3)vessel.upAxis * 4);
        }
    }
}
