using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpCommon.Markers;
using System;

namespace LmpClient.Windows.Markers
{
    /// <summary>
    /// Everything that the markers say, in the window, on the map and in flight
    /// </summary>
    public static class MarkersTexts
    {
        private static MarkersWindowText Text => LocalizationContainer.MarkersWindowText;

        public static string Refused(MarkerRefusal reason)
        {
            switch (reason)
            {
                case MarkerRefusal.NoText: return Text.NoText;
                case MarkerRefusal.TooMany: return string.Format(Text.TooMany, MarkerList.MaxPerPlayer);
                case MarkerRefusal.ServerIsFull: return Text.ServerIsFull;
                case MarkerRefusal.Gone: return Text.Gone;
                case MarkerRefusal.TooFast: return Text.TooFast;
                default: return Text.Refused;
            }
        }

        public static string SetBy(SharedMarker marker) =>
            string.Format(marker.ChangedBy.Length == 0 ? Text.SetBy : Text.SetAndChangedBy, marker.Player, marker.ChangedBy);

        public static string Distance(double meters) => string.Format(Text.Distance, Length(meters));

        public static string Place(SharedMarker marker, string body) => marker.InSpace
            ? string.Format(Text.InSpace, body, Length(marker.Altitude))
            : $"{body}, {Angle(marker.Latitude, Text.North, Text.South)} {Angle(marker.Longitude, Text.East, Text.West)}";

        private static string Angle(double degrees, string positive, string negative) => $"{Math.Abs(degrees):0.00}° {(degrees < 0 ? negative : positive)}";

        private static string Length(double meters)
        {
            if (meters < 1000) return $"{meters:0} m";
            if (meters < 100000) return $"{meters / 1000:0.0} km";
            return meters < 1e9 ? $"{meters / 1000:N0} km" : string.Format(Text.MillionKm, meters / 1e9);
        }
    }
}
