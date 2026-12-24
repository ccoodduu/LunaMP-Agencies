namespace LmpCommon.Aboard
{
    /// <summary>
    /// What a player with a role wants from the game that simulates the vessel
    /// </summary>
    public enum OrderKind : byte
    {
        /// <summary>
        /// The next stage. The pilot answers with all stages as they are
        /// </summary>
        Stage,
        ActionGroup,

        /// <summary>
        /// A button in the menu of a part
        /// </summary>
        Button,

        /// <summary>
        /// A switch or slider in the menu of a part
        /// </summary>
        Field,

        /// <summary>
        /// Opens or closes a tank
        /// </summary>
        Flow,

        /// <summary>
        /// Moves a resource from one part to another
        /// </summary>
        Pump,

        /// <summary>
        /// Which tank is emptied first
        /// </summary>
        Priority,

        Target,
    }
}
