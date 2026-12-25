namespace LmpClient.Localization.Structures
{
    public class BannedPartsResourcesWindowText
    {
        public string Title { get; set; } = "This craft cannot be launched here";
        public string Text { get; set; } = "has parts or resources that this server does not allow:";
        public string BannedParts { get; set; } = "Parts:";
        public string BannedResources { get; set; } = "Resources:";
        public string TooManyParts { get; set; } = "The craft has too many parts. The most that this server allows:";
    }
}
