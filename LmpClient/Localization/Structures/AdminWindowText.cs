namespace LmpClient.Localization.Structures
{
    public class AdminWindowText
    {
        public string Title { get; set; } = "Administration";
        public string Password { get; set; } = "Admin password of the server:";

        public string ConfirmDialogTitle { get; set; } = "Confirmation";

        public string BanText { get; set; } = "Do you really want to ban this player?";
        public string KickText { get; set; } = "Do you really want to kick this player?";
        public string Reason { get; set; } = "Reason:";

        public string Players { get; set; } = "Players";
        public string Agencies { get; set; } = "Agencies";
        public string LaunchSites { get; set; } = "Launch sites";
        public string AgenciesHere { get; set; } = "Agencies on this server:";
        public string SoloAgency { get; set; } = "{0}  [{1} members, solo]";
        public string PublicAgency { get; set; } = "{0}  [{1} members, public]";
        public string SelectAgency { get; set; } = "Select an agency above to inspect or cheat.";
        public string Selected { get; set; } = "Selected: {0}";
        public string Balances { get; set; } = "Funds={0:N0}  Sci={1:N1}  Rep={2:N1}  Tech={3}";
        public string Delete { get; set; } = "Delete (force)";
        public string Rename { get; set; } = "Rename";
        public string MoveTo { get; set; } = "Move / set owner for {0}:";
        public string MemberOf { get; set; } = "  {0}  (from '{1}')";
        public string OwnerOf { get; set; } = "  {0}  (from '{1}')  [owner]";
        public string MoveHere { get; set; } = "Move here";
        public string SetOwner { get; set; } = "Set owner";
        public string Cheats { get; set; } = "=== Cheats ===";
        public string Funds { get; set; } = "Funds";
        public string SetFunds { get; set; } = "Set funds";
        public string Science { get; set; } = "Science";
        public string SetScience { get; set; } = "Set science";
        public string Reputation { get; set; } = "Rep";
        public string SetReputation { get; set; } = "Set rep";
        public string TechId { get; set; } = "Tech id";
        public string UnlockTech { get; set; } = "Unlock tech";
        public string Contract { get; set; } = "Contract";
        public string Complete { get; set; } = "Complete";
        public string Cancel { get; set; } = "Cancel";

        public string Assignments { get; set; } = "Launch-site assignments";
        public string FirstComes { get; set; } = "One agency per site. An agency without a site gets the first free one it launches from.";
        public string FirstComesToBase { get; set; } = "One agency per base. An agency without a base gets the first free one it launches from. The space center is open to everybody.";
        public string OnlyAssigned { get; set; } = "One agency per site. Agencies with no assignments cannot launch, including at KSC.";
        public string NotEnforced { get; set; } = "Enforcement is off. You can prepare assignments here; normal launch access still applies.";
        public string WaitingForSites { get; set; } = "Waiting for assignment data. This server may need the agency launch-site update.";
        public string KonstructsBroken { get; set; } = "Kerbal Konstructs integration unavailable: {0}";
        public string ChooseAgency { get; set; } = "1. Choose an agency";
        public string OneSite { get; set; } = "{0} site";
        public string SiteCount { get; set; } = "{0} sites";
        public string NoAgencies { get; set; } = "No agencies received yet.";
        public string AssignSites { get; set; } = "2. Assign launch sites";
        public string Search { get; set; } = "Search";
        public string Refresh { get; set; } = "Refresh";
        public string SelectFirst { get; set; } = "Select an agency to enable assignment actions.";
        public string AssigningTo { get; set; } = "Assigning to {0}";
        public string EnterPassword { get; set; } = "Enter the admin password above to make changes.";
        public string NotLoaded { get; set; } = "Not loaded in this client";
        public string Unassigned { get; set; } = "Unassigned";
        public string AssignedTo { get; set; } = "Assigned to {0}";
        public string Assign { get; set; } = "Assign to selected";
        public string Move { get; set; } = "Move to selected";
        public string Unassign { get; set; } = "Unassign";
        public string NoMatch { get; set; } = "No matching sites. Refresh after the space centre has loaded.";
        public string ListMeans { get; set; } = "The list uses sites loaded in this client. Changes appear after the server confirms them.";
        public string LastReply { get; set; } = "Last server reply: {0}";
        public string ConfirmRemoval { get; set; } = "Remove this site from {0}?";
        public string ConfirmMoving { get; set; } = "Move this site from {0} to {1}?";
        public string LeavesNone { get; set; } = "This leaves the current owner with no assigned launch sites.";
        public string ConfirmUnassign { get; set; } = "Confirm unassign";
        public string ConfirmMove { get; set; } = "Confirm move";
    }
}
