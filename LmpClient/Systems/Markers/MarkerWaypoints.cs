using FinePrint;
using FinePrint.Utilities;
using KSP.UI.Screens.Mapview;
using LmpClient.Systems.PlayerColorSys;
using LmpClient.Windows.Markers;
using LmpCommon.Agency;
using LmpCommon.Markers;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.Markers
{
    /// <summary>
    /// Shows the markers on the map as KSP's waypoints. KSP removes them with every scene, and never gets to save them.
    /// </summary>
    internal class MarkerWaypoints
    {
        private readonly Dictionary<Guid, Waypoint> _waypoints = new Dictionary<Guid, Waypoint>();
        private SharedMarker[] _shown;

        internal void Show(SharedMarker[] markers)
        {
            if (!HasMap)
            {
                _waypoints.Clear();
                _shown = null;
                return;
            }

            if (_shown != markers || _waypoints.Values.Any(w => !w.node)) Create(markers);
            _shown = markers;
            foreach (var marker in markers.Where(m => m.InSpace && _waypoints.ContainsKey(m.Id)))
                _waypoints[marker.Id].orbitPosition = MarkerPlace.PositionOf(marker, _waypoints[marker.Id].celestialBody);
        }

        internal void Navigate(SharedMarker marker)
        {
            if (!MarkerSystem.CanMarkOwnPlace || !_waypoints.TryGetValue(marker.Id, out var waypoint)) return;

            if (IsNavigating(marker))
            {
                StopNavigating();
                return;
            }
            NavWaypoint.fetch.Setup(waypoint);
            NavWaypoint.fetch.Activate();
        }

        /// <summary>
        /// Not before the flight is ready: KSP's navigation never finds the navball when somebody asks for it too early.
        /// </summary>
        internal bool IsNavigating(SharedMarker marker) => MarkerSystem.CanMarkOwnPlace && _waypoints.TryGetValue(marker.Id, out var waypoint) &&
                                                           NavWaypoint.fetch.IsActive && NavWaypoint.fetch.IsUsing(waypoint);

        private static bool HasMap => (HighLogic.LoadedSceneIsFlight || HighLogic.LoadedScene == GameScenes.TRACKSTATION) &&
                                      MapView.fetch && MapView.MapCamera && MapViewCanvasUtil.NodeContainer;

        private static void StopNavigating()
        {
            NavWaypoint.fetch.Clear();
            NavWaypoint.fetch.Deactivate();
        }

        private void Create(SharedMarker[] markers)
        {
            var gone = _shown?.Where(old => markers.All(m => m.Id != old.Id)) ?? new SharedMarker[0];
            if (gone.Any(IsNavigating)) StopNavigating();
            foreach (var waypoint in _waypoints.Values) WaypointManager.RemoveWaypoint(waypoint);
            _waypoints.Clear();

            foreach (var marker in markers)
            {
                var body = MarkerPlace.BodyOf(marker);
                if (body) _waypoints[marker.Id] = Create(marker, body);
            }
        }

        private static Waypoint Create(SharedMarker marker, CelestialBody body)
        {
            var waypoint = new Waypoint
            {
                navigationId = marker.Id,
                id = "custom",
                seed = marker.Text.GetHashCode(),
                name = marker.Text,
                celestialName = body.GetName(),
                latitude = marker.Latitude,
                longitude = marker.Longitude,
                isOnSurface = !marker.InSpace,
                isNavigatable = !marker.InSpace,
                altitude = marker.Altitude - (marker.InSpace ? 0 : CelestialUtilities.TerrainAltitude(body, marker.Latitude, marker.Longitude)),
            };
            waypoint.SetFadeRange();
            WaypointManager.AddWaypoint(waypoint);

            var color = PlayerColorSystem.Singleton.GetPlayerTextColor(marker.Player);
            waypoint.node.OnUpdateVisible += (node, icon) => icon.color = new Color(color.r, color.g, color.b, icon.color.a);
            waypoint.node.OnUpdateCaption += (node, caption) =>
            {
                if (string.IsNullOrEmpty(caption.Header)) return;
                caption.Header = $"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{AgencyPresentationPolicy.EscapeTmp(marker.Text)}</color>";
                caption.captionLine1 = MarkersTexts.SetBy(marker.Player);
                caption.captionLine2 = MarkerLabels.TryGetDistance(marker, out var distance) ? MarkersTexts.Distance(distance) : null;
            };
            return waypoint;
        }
    }
}
