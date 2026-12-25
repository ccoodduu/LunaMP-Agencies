using LmpCommon.Agency;

namespace LmpClient.Localization.Structures
{
    /// <summary>{0} is the build, of the server when there are two, or what went wrong.</summary>
    public class UpdateWindowText : LatestReleaseText
    {
        public string Title { get; set; } = "New update available";
        public string Text { get; set; } = "There is a new version of LMP available for download";
        public string StillCompatible { get; set; } = "Your current LMP version is compatible with the latest version";
        public string NotCompatible { get; set; } = "Your current LMP version is not compatible with the latest version";
        public string Changelog { get; set; } = "Changelog";
        public string CurrentVersion { get; set; } = "Your current version:";
        public string LatestVersion { get; set; } = "Latest version:";

        public string AgenciesTitle { get; set; } = "LMP Agencies update";
        public string Current { get; set; } = "Current: agencies.{0}";
        public string Latest { get; set; } = "Latest: agencies.{0}";
        public string OpenPage { get; set; } = "Open the download page";
        public string Retry { get; set; } = "Retry";
        public string UpdateOnExit { get; set; } = "Update on exit";
        public string Skip { get; set; } = "Skip this version";
        public string Later { get; set; } = "Later";
        public string Close { get; set; } = "Close";
        public string Status { get; set; } = "Status: {0}";
        public string AlwaysUpdate { get; set; } = "Always update automatically";
        public string Relaunch { get; set; } = "Relaunch KSP after updating";

        public string WillInstall { get; set; } = "agencies.{0} will install when KSP closes.";
        public string Downloading { get; set; } = "Downloading agencies.{0}...";
        public string Updated { get; set; } = "Updated to agencies.{0}";
        public string NoEffect { get; set; } = "Update to agencies.{0} did not take effect.";
        public string LastHadNoEffect { get; set; } = "The previous install of agencies.{0} did not take effect.";
        public string Failed { get; set; } = "Update to agencies.{0} failed.";
        public string FailedBecause { get; set; } = "Update failed: {0}";
        public string NotDownloaded { get; set; } = "Update download failed: {0}";
        public string ConnectionSilent { get; set; } = "Update download failed: the connection is silent.";
        public string NotVerified { get; set; } = "Update download failed verification.";
        public string InvalidPackage { get; set; } = "Invalid update package.";
        public string NoResult { get; set; } = "The installer ended without a result.";
        public string ServerIsNewer { get; set; } = "The server has build {0}, and you have the older build {1}. Get the same one as the host from {2}.";
        public string ServerIsOlder { get; set; } = "The server has the older build {0}, and you have build {1}. Ask the host to update the server with {2}.";
    }
}
