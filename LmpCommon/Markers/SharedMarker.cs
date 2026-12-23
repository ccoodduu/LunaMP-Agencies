using System;

namespace LmpCommon.Markers
{
    /// <summary>
    /// A place with a text that several players see, see docs/design/markers.md
    /// </summary>
    public class SharedMarker
    {
        public Guid Id;
        public string Text = string.Empty;

        /// <summary>
        /// The player who set it
        /// </summary>
        public string Player = string.Empty;

        /// <summary>
        /// The other player who wrote the text that it has now, or empty
        /// </summary>
        public string ChangedBy = string.Empty;

        /// <summary>
        /// The agency of the player who set it. Only that one decides who sees it.
        /// </summary>
        public Guid OwnerAgencyId;

        /// <summary>
        /// The only agency that sees it. Empty for everybody.
        /// </summary>
        public Guid AgencyId;

        /// <summary>
        /// The name of the celestial body
        /// </summary>
        public string Body = string.Empty;

        public double Latitude;

        /// <summary>
        /// In space it is counted against the stars. Everywhere else it turns with the body.
        /// </summary>
        public double Longitude;

        /// <summary>
        /// Above the sea, in meters
        /// </summary>
        public double Altitude;

        public bool InSpace;

        /// <summary>
        /// The longitude on the body when it has turned by the given angle since the start of the universe
        /// </summary>
        public double LongitudeAt(double rotation) => InSpace ? Normalize(Longitude - rotation) : Longitude;

        /// <summary>
        /// The longitude to keep for a place that is now at the given longitude of the body
        /// </summary>
        public static double LongitudeToKeep(double longitude, double rotation, bool inSpace) => Normalize(inSpace ? longitude + rotation : longitude);

        private static double Normalize(double degrees)
        {
            degrees %= 360;
            if (degrees > 180) return degrees - 360;
            return degrees <= -180 ? degrees + 360 : degrees;
        }

        public SharedMarker Copy() => (SharedMarker)MemberwiseClone();
    }
}
