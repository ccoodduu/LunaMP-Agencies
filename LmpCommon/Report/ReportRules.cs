namespace LmpCommon.Report
{
    /// <summary>
    /// The limits of a report, see docs/design/report.md. Nobody can make the others send, or the server keep, more than this.
    /// </summary>
    public static class ReportRules
    {
        /// <summary>
        /// Of a log, counted from its end
        /// </summary>
        public const int LogBytes = 5 << 20;

        /// <summary>
        /// Of a log that is only there in case it helps, like the one of a session that ended well
        /// </summary>
        public const int OtherLogBytes = 1 << 20;

        public const int PieceBytes = 4096;

        /// <summary>
        /// Between two pieces, so that a report takes about 80 KB/s of the line
        /// </summary>
        public const int PieceMs = 50;

        /// <summary>
        /// Of the zip of one game or of the server
        /// </summary>
        public const int PartBytes = 4 << 20;

        public const int SecondsBetweenReports = 60;

        public const int ReportsPerHour = 10;

        /// <summary>
        /// Without any piece from a player. A game needs some seconds to collect its part.
        /// </summary>
        public const double SilentSeconds = 30;

        public const double MostSeconds = 180;

        public const int TextLength = 1000;

        public const int FilesOnServer = 10;
    }
}
