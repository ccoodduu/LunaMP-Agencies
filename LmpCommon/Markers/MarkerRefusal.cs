namespace LmpCommon.Markers
{
    /// <summary>
    /// Why a marker was not set or changed
    /// </summary>
    public enum MarkerRefusal
    {
        None = 0,
        NoText = 1,
        NoPlace = 2,

        /// <summary>
        /// This player has too many
        /// </summary>
        TooMany = 3,

        /// <summary>
        /// All players together have too many
        /// </summary>
        ServerIsFull = 4,

        /// <summary>
        /// Somebody has removed it in the meantime
        /// </summary>
        Gone = 5,
        TooFast = 6,
    }
}
