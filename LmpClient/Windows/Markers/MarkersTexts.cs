using LmpCommon.Markers;
using System;

namespace LmpClient.Windows.Markers
{
    /// <summary>
    /// Everything that the markers say, in the window, on the map and in flight
    /// </summary>
    public static class MarkersTexts
    {
        public const string Button = "Markers";
        public const string ButtonTooltip = "Places that the players mark for each other";
        public const string Title = "Markers";
        public const string NewMarker = "New marker:";
        public const string OnlyAgency = "Only for my agency";
        public const string OwnPlace = "Where I am";
        public const string OwnPlaceTooltip = "Marks the place of the vessel or kerbal you control";
        public const string OnMap = "Choose on the map";
        public const string OnMapTooltip = "Open the map first";
        public const string ClickOnMap = "Click on a planet or an orbit.";
        public const string NothingThere = "There is no planet and no orbit at this place.";
        public const string None = "There are no markers yet. Write a text above and choose a place.";
        public const string ShowWay = "Navigate";
        public const string StopWay = "Stop";
        public const string ShowWayTooltip = "Shows the way on the navball";
        public const string Change = "Change";
        public const string Remove = "Remove";
        public const string Save = "Save";
        public const string Cancel = "Cancel";
        public const string Show = "Show markers on the map and in flight";

        public static string Refused(MarkerRefusal reason)
        {
            switch (reason)
            {
                case MarkerRefusal.NoText: return "The marker needs a text.";
                case MarkerRefusal.TooMany: return $"You have set {MarkerList.MaxPerPlayer} markers already. Remove one first.";
                case MarkerRefusal.ServerIsFull: return "The players have too many markers together. Remove one first.";
                case MarkerRefusal.Gone: return "Somebody has removed this marker.";
                case MarkerRefusal.TooFast: return "Too many changes at once. Wait a few seconds.";
                default: return "The server refused this marker.";
            }
        }

        public static string SetBy(SharedMarker marker) =>
            marker.ChangedBy.Length == 0 ? $"set by {marker.Player}" : $"set by {marker.Player}, text by {marker.ChangedBy}";

        public static string Distance(double meters) => $"{Length(meters)} away";

        public static string Place(SharedMarker marker, string body) => marker.InSpace
            ? $"{body}, {Length(marker.Altitude)} above the sea, in space"
            : $"{body}, {Angle(marker.Latitude, "N", "S")} {Angle(marker.Longitude, "E", "W")}";

        private static string Angle(double degrees, string positive, string negative) => $"{Math.Abs(degrees):0.00}° {(degrees < 0 ? negative : positive)}";

        private static string Length(double meters)
        {
            if (meters < 1000) return $"{meters:0} m";
            if (meters < 100000) return $"{meters / 1000:0.0} km";
            return meters < 1e9 ? $"{meters / 1000:N0} km" : $"{meters / 1e9:N1} million km";
        }
    }
}
