namespace LmpClient.Localization.Structures
{
    /// <summary>
    /// {0} is a player, a launch site or what the server said.
    /// </summary>
    public class AgencyMessageText
    {
        public string JoinRequest { get; set; } = "Join request from {0}";
        public string JoinApproved { get; set; } = "Your join request was approved. Reconnect to apply.";
        public string JoinRejected { get; set; } = "Your join request was rejected.";
        public string Succeeded { get; set; } = "OK: {0}";
        public string Failed { get; set; } = "Err: {0}";

        public string WaitingForSites { get; set; } = "Waiting for agency launch-site assignments.";
        public string NoAgency { get; set; } = "You do not have an agency.";
        public string NotYourSite { get; set; } = "This launch site is not assigned to your agency.";
        public string OthersSite { get; set; } = "{0} belongs to {1}. Your agency launches from {2}.";
        public string OthersSiteChooseFree { get; set; } = "{0} belongs to {1}. Choose a launch site that nobody owns yet; your first launch makes it yours.";
        public string OthersBase { get; set; } = "{0} is the base of {1}. The launch pad and the runway of the space center are open to everybody.";
        public string AnotherAgency { get; set; } = "another agency";
        public string KonstructsBroken { get; set; } = "Kerbal Konstructs integration is unavailable. See KSP.log.";

        public string NoSiteForEditor { get; set; } = "Your agency has no available launch sites for this editor.";
        public string SitesAreAssigned { get; set; } = "Agency assignments control access";
        public string EveryBaseIsOpen { get; set; } = "Every base is open on this server";

        public string SiteOf { get; set; } = "Assigned: {0}";

        public string AgencyWithoutName { get; set; } = "Agency";

        public string DockRequested { get; set; } = "Docking permission requested. Hold position while the owning agency responds.";
        public string DockWait { get; set; } = "Wait until the docking is confirmed.";
        public string DockApproved { get; set; } = "Docking approved. Approach again if needed before permission expires.";
        public string DockNotPossible { get; set; } = "Docking was not possible: {0} Both vessels are separate again.";
        public string DockNotSaved { get; set; } = "The server cannot save this docking.";
        public string DockCraftChanged { get; set; } = "Craft changed while docking confirmation was pending.";
        public string DockEconomyChanged { get; set; } = "Craft changed while economy topology confirmation was pending.";
        public string DockTimedOut { get; set; } = "Docking confirmation timed out. Reconnect to reload the authoritative craft.";

        public string BoardingInterrupted { get; set; } = "Boarding interrupted; reload authoritative craft.";
        public string BoardingTimedOut { get; set; } = "Boarding confirmation timed out.";

        public string SplitFailed { get; set; } = "Cannot confirm split: {0}";
        public string SplitSessionChanged { get; set; } = "Split publication session changed.";

        public string RecoveryInterrupted { get; set; } = "Recovery interrupted; reload authoritative state.";

        public string TooManyRemovals { get; set; } = "Too many pending vessel removals.";
    }
}
