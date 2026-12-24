namespace LmpClient.Localization.Structures
{
    /// <summary>
    /// {0} is a player, {1} a craft or parts, and {2} the building or a number.
    /// </summary>
    public class SharedEditorText
    {
        public string BuildsWithYou { get; set; } = "{0} builds with you.";
        public string BuildsThere { get; set; } = "{0} builds {1} in the {2}. You can join there from the status window.";
        public string NobodyBuilds { get; set; } = "Nobody builds this craft any longer.";
        public string Launched { get; set; } = "{0} launches the craft. You can go on with yours.";
        public string Left { get; set; } = "{0} no longer builds with you.";
        public string PartsLost { get; set; } = "{0} had parts in the hand that have no place on the craft any longer. They are gone: {1}.";
        public string MorePartsLost { get; set; } = "{0} had parts in the hand that have no place on the craft any longer. They are gone: {1} and {2} more.";
        public string WasFasterInHand { get; set; } = "{0} was faster at the place of your {1}. It is in your hand.";
        public string WasFasterBeside { get; set; } = "{0} was faster at the place of your {1}. It is beside the craft.";

        public string Alone { get; set; } = "You build alone again.";
        public string AloneMissingParts { get; set; } = "You build alone again: your game does not have {0}.";
        public string AloneBroken { get; set; } = "You build alone again: {0}.";
        public string AloneNotLoaded { get; set; } = "You build alone again: the craft of the others could not be loaded.";
        public string AloneRefused { get; set; } = "You build alone again: the server did not accept your craft.";

        public string TooLarge { get; set; } = "This craft is too large to build it together.";
        public string OwnSaved { get; set; } = "Your own craft is saved as {0}.";
        public string OwnName { get; set; } = "{0} (own)";
        public string OwnNameWithNumber { get; set; } = "{0} (own {1})";
        public string NothingToUndo { get; set; } = "You have nothing to take back, or the part is still in your hand.";
    }
}
