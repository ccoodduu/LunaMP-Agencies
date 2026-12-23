using LmpClient.Systems.Label;
using LmpClient.Systems.PlayerColorSys;
using LmpClient.Windows.Markers;
using LmpCommon.Markers;
using System;
using UnityEngine;

namespace LmpClient.Systems.Markers
{
    /// <summary>
    /// The markers in flight: the text and the distance above the place itself. KSP's key for labels (F4) hides them as well.
    /// </summary>
    public static class MarkerLabels
    {
        private const float DotSize = 6;

        /// <summary>
        /// How far a line of sight may go below the sea before the planet hides a marker. Hills often lift both ends.
        /// </summary>
        private const double BelowHorizon = 200;

        private static readonly Vector2 Size = new Vector2(400, 34);
        private static GUIStyle _text, _shadow;

        internal static void Draw()
        {
            var markers = MarkerSystem.Singleton.Markers;
            if (markers.Length == 0 || Event.current.type != EventType.Repaint || !MarkerSystem.Shown || !PlayerNameTags.AreShown()) return;

            if (_text == null)
            {
                _text = new GUIStyle(HighLogic.Skin.label)
                {
                    font = HighLogic.Skin.font, alignment = TextAnchor.LowerCenter, fontStyle = FontStyle.Bold, fontSize = 13, wordWrap = false,
                    clipping = TextClipping.Overflow, padding = new RectOffset(), richText = false
                };
                _shadow = new GUIStyle(_text) { normal = { textColor = Color.black } };
            }

            foreach (var marker in markers)
            {
                if (!TryGetLabel(marker, out var text, out var position)) continue;

                var place = new Rect(position.x - Size.x / 2, position.y - Size.y - DotSize, Size.x, Size.y);
                var color = PlayerColorSystem.Singleton.GetPlayerTextColor(marker.Player);
                GUI.Label(new Rect(place.position + Vector2.one, Size), text, _shadow);
                _text.normal.textColor = color;
                GUI.Label(place, text, _text);
                DrawDot(position, DotSize + 2, Color.black);
                DrawDot(position, DotSize, color);
            }
        }

        /// <summary>
        /// The text and the place on the screen in pixels from the top left, unless the marker is behind the camera or the planet.
        /// </summary>
        public static bool TryGetLabel(SharedMarker marker, out string text, out Vector2 position)
        {
            text = null;
            position = Vector2.zero;
            var camera = FlightCamera.fetch ? FlightCamera.fetch.mainCamera : null;
            if (!camera || !TryGetDistance(marker, out var distance)) return false;

            var body = FlightGlobals.ActiveVessel.mainBody;
            var place = MarkerPlace.PositionOf(marker, body);
            var screen = camera.WorldToScreenPoint(place);
            if (screen.z <= 0 || IsBehind(body, camera.transform.position, place)) return false;

            text = $"{marker.Text}\n{MarkersTexts.Distance(distance)}";
            position = new Vector2(screen.x, Screen.height - screen.y);
            return true;
        }

        /// <summary>
        /// False outside of flight, and at another body
        /// </summary>
        public static bool TryGetDistance(SharedMarker marker, out double distance)
        {
            distance = 0;
            if (!MarkerSystem.CanMarkOwnPlace || FlightGlobals.ActiveVessel.mainBody.bodyName != marker.Body) return false;

            distance = Vector3d.Distance(FlightGlobals.ActiveVessel.GetWorldPos3D(), MarkerPlace.PositionOf(marker, FlightGlobals.ActiveVessel.mainBody));
            return true;
        }

        private static bool IsBehind(CelestialBody body, Vector3d camera, Vector3d place)
        {
            var way = place - camera;
            var nearest = Math.Max(0, Math.Min(1, Vector3d.Dot(body.position - camera, way) / way.sqrMagnitude));
            return (camera + way * nearest - body.position).magnitude < body.Radius - BelowHorizon;
        }

        private static void DrawDot(Vector2 center, float size, Color color)
        {
            var before = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(center.x - size / 2, center.y - size / 2, size, size), Texture2D.whiteTexture);
            GUI.color = before;
        }
    }
}
