namespace LmpCommon.Report
{
    /// <summary>
    /// How far the part of one player, or of the server, is
    /// </summary>
    public enum ReportPartState
    {
        /// <summary>
        /// Nothing yet, or some pieces
        /// </summary>
        Coming = 0,
        Complete = 1,

        /// <summary>
        /// The player does not share the log
        /// </summary>
        Declined = 2,

        /// <summary>
        /// The player left, or the game ended, before all was there
        /// </summary>
        Gone = 3,

        /// <summary>
        /// Nothing came for too long, or pieces that do not fit
        /// </summary>
        Silent = 4,

        /// <summary>
        /// The game or the server could not make its part
        /// </summary>
        Failed = 5,
    }
}
