namespace LmpClient.Localization.Structures
{
    /// <summary>
    /// {0} is a player, or a time or a distance.
    /// </summary>
    public class MissionControlWindowText
    {
        public string Button { get; set; } = "Mission control";
        public string ButtonTooltip { get; set; } = "Follow the flights of the others";
        public string Title { get; set; } = "Mission control";
        public string NobodyFlies { get; set; } = "nobody flies it";
        public string AlsoUnmanned { get; set; } = "Also vessels that nobody flies";
        public string NoFlights { get; set; } = "Nobody flies at the moment.";
        public string ShowOnMap { get; set; } = "Show on the map";

        public string MissionTime { get; set; } = "Mission time";
        public string Stage { get; set; } = "Stage";
        public string Altitude { get; set; } = "Altitude";
        public string AboveGround { get; set; } = "Above ground";
        public string OrbitalSpeed { get; set; } = "Orbital speed";
        public string SurfaceSpeed { get; set; } = "Surface speed";
        public string Throttle { get; set; } = "Throttle";
        public string Apoapsis { get; set; } = "Apoapsis";
        public string Periapsis { get; set; } = "Periapsis";
        public string NextManeuver { get; set; } = "Next maneuver";
        public string Crew { get; set; } = "Crew";
        public string NoCrew { get; set; } = "nobody aboard";

        public string Pilot { get; set; } = "flown by {0}";
        public string In { get; set; } = "in {0}";
        public string Ago { get; set; } = "{0} ago";
        public string MillionKm { get; set; } = "{0:N2} million km";
    }
}
