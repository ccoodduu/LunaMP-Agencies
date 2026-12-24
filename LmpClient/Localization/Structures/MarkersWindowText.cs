namespace LmpClient.Localization.Structures
{
    /// <summary>
    /// {0} is a player, and {1} the one who changed the text, or {0} is a place and {1} and {2} are heights or degrees.
    /// </summary>
    public class MarkersWindowText
    {
        public string Button { get; set; } = "Markers";
        public string ButtonTooltip { get; set; } = "Places that the players mark for each other";
        public string Title { get; set; } = "Markers";
        public string NewMarker { get; set; } = "New marker:";
        public string OnlyAgency { get; set; } = "Only for my agency";
        public string OwnPlace { get; set; } = "Where I am";
        public string OwnPlaceTooltip { get; set; } = "Marks the place of the vessel or kerbal you control";
        public string OnMap { get; set; } = "Choose on the map";
        public string OnMapTooltip { get; set; } = "Open the map first";
        public string ClickOnMap { get; set; } = "Click on a planet or an orbit.";
        public string NothingThere { get; set; } = "There is no planet and no orbit at this place.";
        public string None { get; set; } = "There are no markers yet. Write a text above and choose a place.";
        public string ShowWay { get; set; } = "Navigate";
        public string StopWay { get; set; } = "Stop";
        public string ShowWayTooltip { get; set; } = "Shows the way on the navball";
        public string Change { get; set; } = "Change";
        public string Remove { get; set; } = "Remove";
        public string Save { get; set; } = "Save";
        public string Cancel { get; set; } = "Cancel";
        public string Show { get; set; } = "Show markers on the map and in flight";

        public string NoText { get; set; } = "The marker needs a text.";
        public string TooMany { get; set; } = "You have set {0} markers already. Remove one first.";
        public string ServerIsFull { get; set; } = "The players have too many markers together. Remove one first.";
        public string Gone { get; set; } = "Somebody has removed this marker.";
        public string TooFast { get; set; } = "Too many changes at once. Wait a few seconds.";
        public string Refused { get; set; } = "The server refused this marker.";

        public string SetBy { get; set; } = "set by {0}";
        public string SetAndChangedBy { get; set; } = "set by {0}, text by {1}";
        public string Distance { get; set; } = "{0} away";
        public string InSpace { get; set; } = "{0}, {1} above the sea, in space";
        public string North { get; set; } = "N";
        public string South { get; set; } = "S";
        public string East { get; set; } = "E";
        public string West { get; set; } = "W";
        public string MillionKm { get; set; } = "{0:N1} million km";
    }
}
