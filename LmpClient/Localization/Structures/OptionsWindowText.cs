using Lidgren.Network;

namespace LmpClient.Localization.Structures
{
    public class OptionsWindowText
    {
        public string Title { get; set; } = "Options";
        public string Language { get; set; } = "Language:";
        public string Color { get; set; } = "Your color:";
        public string Red { get; set; } = "R:";
        public string Green { get; set; } = "G:";
        public string Blue { get; set; } = "B:";
        public string Random { get; set; } = "Random";
        public string Set { get; set; } = "Use it";
        public string InterpolationSettings { get; set; } = "Interpolation settings";
        public string EnableInterpolation { get; set; } = "Enable interpolation";
        public string InterpolationOffset { get; set; } = "Interpolation offset:";
        public string GenerateLmpModControl { get; set; } = "Make a mod list for the server";
        public string GenerateUniverse { get; set; } = "Make a server's universe from a saved game";
        public string NetworkSettings { get; set; } = "Network";
        public string CannotChangeWhileConnected { get; set; } = "Only in the main menu";
        public string ResetNetwork { get; set; } = "Reset network";
        public string Mtu { get; set; } = $"MTU (Default: {NetPeerConfiguration.kDefaultMTU}):";
        public string AutoExpandMtu { get; set; } = "Auto expand MTU";
        public string ConnectionTimeout { get; set; } = "The connection ends after so much silence (default 15 s):";
        public string GeneralSettings { get; set; } = "General";
        public string IgnoreSyncChecks { get; set; } = "Sync also when it is dangerous for the vessel";
        public string ChatBuffer { get; set; } = "Lines that the chat keeps:";

        public string VerboseDiagnostics { get; set; } = "Verbose diagnostics";
        public string VerboseDiagnosticsMeans { get; set; } = "Writes detailed playtest logs to KSP.log. Restart KSP to include startup.";

        public string AgencyDisplay { get; set; } = "Agency flags and colours";
        public string TintVessels { get; set; } = "Tint vessels with agency colour";
        public string TrackingListFlags { get; set; } = "Agency flags in tracking station list";
        public string AutoCraftFlag { get; set; } = "Launch default-flag craft with agency flag";
        public string AutoCraftFlagTooltip { get; set; } = "The agency flag is painted on the craft's flag parts, so every player who sees the craft sees it.";
        public string Nameplates { get; set; } = "Agency nameplates over rival craft";
        public string NameplateRange { get; set; } = "Nameplate range: {0:0.0} km";
        public string SiteFlags { get; set; } = "Agency flags over launch sites";
        public string ChatFlags { get; set; } = "Agency flags in chat and player list";
        public string WindowFlags { get; set; } = "Agency flags in agency window";
        public string ExactVersions { get; set; } = "The same list with exact versions";
        public string ForHosts { get; set; } = "For the host";
    }
}
