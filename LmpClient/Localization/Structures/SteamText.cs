namespace LmpClient.Localization.Structures
{
    /// <summary>
    /// {0} is the name of the friend.
    /// </summary>
    public class SteamText
    {
        public string Friends { get; set; } = "Steam friends:";
        public string NoSteam { get; set; } = "Start Steam to join a friend.";
        public string SteamRefuses { get; set; } = "Steam does not start for KSP. Does this Steam account have the game?";
        public string NobodyPlays { get; set; } = "Nobody can be joined right now.";
        public string Join { get; set; } = "Join";
        public string Cancel { get; set; } = "Cancel";
        public string PasswordNeeded { get; set; } = "The server of {0} wants a password:";

        public string Question { get; set; } = "Leave this game and join {0}?";
        public string Stay { get; set; } = "Stay";
        public string LeaveFirst { get; set; } = "You join {0} as soon as you are in the main menu.";

        public string Waiting { get; set; } = "Waiting for {0}...";
        public string NoAnswer { get; set; } = "{0} does not answer.";
        public string NotOnServer { get; set; } = "{0} is not on a server.";
        public string OnlyThroughHost { get; set; } = "Only the host of this server can bring friends. Join the host instead of {0}.";
        public string IsGuest { get; set; } = "{0} joined through a friend too. Join that friend.";
        public string OtherVersion { get; set; } = "{0} has another version of Luna Multiplayer.";
        public string Full { get; set; } = "Too many players have joined through {0}.";
        public string NoFriend { get; set; } = "You can only join your Steam friends.";
        public string ServerSilent { get; set; } = "{0} answers, but the server does not.";
        public string FriendLeft { get; set; } = "{0} left the server, and you were connected through their game.";

        public string Invite { get; set; } = "Invite";
        public string InviteFriends { get; set; } = "Invite friends";
        public string NobodyOnline { get; set; } = "No Steam friend is online.";
        public string Invited { get; set; } = "{0} is invited.";
        public string NotInvited { get; set; } = "Steam did not send the invitation to {0}.";

        public string WhoMayJoin { get; set; } = "Who may join through Steam:";
        public string MayFriends { get; set; } = "Friends";
        public string MayInvited { get; set; } = "Only invited";
        public string MayNobody { get; set; } = "Nobody";
        public string AddressWarning { get; set; } = "Whoever joins through you can find out your internet address, and you theirs.";
        public string NoAdmin { get; set; } = "You are connected through {0}, whose game could read the password. Join by address to use this window.";
    }
}
