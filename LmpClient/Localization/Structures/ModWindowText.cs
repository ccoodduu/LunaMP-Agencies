using LmpCommon.ModFile;

namespace LmpClient.Localization.Structures
{
    /// <summary>{0} is a DLC, or a problem from the list</summary>
    public class ModWindowText : ModProblemText
    {
        public string Title { get; set; } = "Your mods do not fit this server";
        public string MandatoryModsNotFound { get; set; } = "These mods are missing. Install them:";
        public string MissingExpansions { get; set; } = "These DLCs are missing:";
        public string MandatoryModsDifferentShaFound { get; set; } = "These mods are another version than the server's. Install the same one:";
        public string Link { get; set; } = "Link";
        public string ForbiddenFilesFound { get; set; } = "The server does not allow these mods. Take them out of GameData:";
        public string NonListedFilesFound { get; set; } = "The server does not know these mods and does not allow them. Take them out of GameData:";
        public string MandatoryPartsNotFound { get; set; } = "These parts are missing:";
        public string ForbiddenPartsFound { get; set; } = "The server does not allow these parts:";

        public string IsNotAllowed { get; set; } = "{0} is not allowed";
        public string DoNotFit { get; set; } = "Your mods do not fit this server. {0}";
        public string DoNotFitAndMore { get; set; } = "Your mods do not fit this server. {0} and {1} more, see the list";
        public string DlcIsMissing { get; set; } = "This server plays with {0}, which you do not have. Install it, or ask the host to play without it.";
        public string DlcIsHidden { get; set; } = "This server plays without {0}, so those parts are hidden";
        public string And { get; set; } = "and";
    }
}
