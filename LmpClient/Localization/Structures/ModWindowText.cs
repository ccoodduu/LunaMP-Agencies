using LmpCommon.ModFile;

namespace LmpClient.Localization.Structures
{
    /// <summary>{0} is a DLC, or a problem from the list</summary>
    public class ModWindowText : ModProblemText
    {
        public string Title { get; set; } = "LunaMultiplayer - Failed Mod Validation";
        public string MandatoryModsNotFound { get; set; } = "Mandatory mods not found:";
        public string MissingExpansions { get; set; } = "Missing expansions:";
        public string MandatoryModsDifferentShaFound { get; set; } = "Mandatory mods with different SHA found:";
        public string Link { get; set; } = "Link";
        public string ForbiddenFilesFound { get; set; } = "Forbidden mods found:";
        public string NonListedFilesFound { get; set; } = "Non listed and forbidden mods found:";
        public string MandatoryPartsNotFound { get; set; } = "Mandatory parts not found:";
        public string ForbiddenPartsFound { get; set; } = "Forbidden parts found:";

        public string IsNotAllowed { get; set; } = "{0} is not allowed";
        public string DoNotFit { get; set; } = "Your mods do not fit this server. {0}";
        public string DoNotFitAndMore { get; set; } = "Your mods do not fit this server. {0} and {1} more, see the list";
        public string DlcIsMissing { get; set; } = "This server plays with {0}, which is not installed here";
        public string DlcIsHidden { get; set; } = "This server plays without {0}, so those parts are hidden";
        public string And { get; set; } = "and";
    }
}
