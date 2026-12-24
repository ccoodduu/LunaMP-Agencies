using System;

namespace LmpClient.Windows.MissionControl
{
    /// <summary>
    /// Everything that the window says
    /// </summary>
    public static class MissionControlTexts
    {
        public const string Button = "Mission control";
        public const string ButtonTooltip = "Follow the flights of the others";
        public const string Title = "Mission control";
        public const string NobodyFlies = "nobody flies it";
        public const string AlsoUnmanned = "Also vessels that nobody flies";
        public const string NoFlights = "Nobody flies at the moment.";
        public const string ShowOnMap = "Show on the map";

        public const string MissionTime = "Mission time";
        public const string Stage = "Stage";
        public const string Altitude = "Altitude";
        public const string AboveGround = "Above ground";
        public const string OrbitalSpeed = "Orbital speed";
        public const string SurfaceSpeed = "Surface speed";
        public const string Throttle = "Throttle";
        public const string Apoapsis = "Apoapsis";
        public const string Periapsis = "Periapsis";
        public const string NextManeuver = "Next maneuver";
        public const string Resources = "Resources";
        public const string Crew = "Crew";
        public const string NoCrew = "nobody aboard";
        public const string Unknown = "-";

        public static string Pilot(string name) => $"flown by {name}";
        public static string Time(double seconds) => KSPUtil.PrintTime(Math.Abs(seconds), 2, false);
        public static string In(double seconds) => seconds >= 0 ? $"in {Time(seconds)}" : $"{Time(seconds)} ago";
        public static string Speed(double metersPerSecond) => $"{metersPerSecond:N1} m/s";
        public static string Percent(double fraction) => $"{fraction * 100:0} %";
        public static string Amount(double amount, double capacity) => $"{amount:N0} / {capacity:N0}";

        public static string Length(double meters) => Math.Abs(meters) < 100000 ? $"{meters:N0} m" : Math.Abs(meters) < 1e9 ? $"{meters / 1000:N1} km" : $"{meters / 1e9:N2} million km";
    }
}
