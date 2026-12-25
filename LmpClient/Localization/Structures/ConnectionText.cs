namespace LmpClient.Localization.Structures
{
    /// <summary>
    /// What happens while a player joins, and why a connection ends. {0} is a name or an address
    /// </summary>
    public class ConnectionText
    {
        public string Preparing { get; set; } = "KSP gets ready for the server: {0} %. This happens once after each start.";
        public string Connecting { get; set; } = "Looking for the server at {0}...";
        public string Joining { get; set; } = "The server answers. The game is loading, step {0} of {1}...";
        public string Starting { get; set; } = "The space center opens...";

        public string NoAnswer { get; set; } = "The server does not answer. Check the address and the port, and ask the host whether the server runs.";
        public string NoSuchAddress { get; set; } = "This address does not exist. Look for a typing mistake.";
        public string WrongPassword { get; set; } = "The password is wrong. Ask the host for it, and write it below the address.";
        public string ServerFull { get; set; } = "The server is full. Wait until somebody leaves, or ask the host for more places.";
        public string NameTaken { get; set; } = "Somebody else on the server has the name {0}. Write another name above.";
        public string NameNotAllowed { get; set; } = "The server does not take the name \"{0}\". Use the letters A to Z, digits, - and _.";
        public string NameTooLong { get; set; } = "The name {0} is too long. This server allows {1} characters.";
        public string StillConnected { get; set; } = "The server has not noticed yet that you left. Try again in a few seconds.";
        public string Banned { get; set; } = "The host has banned you. Ask the host why.";
        public string Kicked { get; set; } = "The host has taken you off the server.";
        public string OtherVersion { get; set; } = "Your Luna Multiplayer is another version than the one of the server. Install the same version as the host.";
        public string ConnectionLost { get; set; } = "The connection to the server is lost. Connect again: your vessels are still there.";
        public string ServerStopped { get; set; } = "The server has stopped. Ask the host when it runs again.";
        public string PlaysAlone { get; set; } = "You play on alone, and nothing of it is saved. Leave to the main menu and connect again.";

        public string Joined { get; set; } = "{0} has joined the game";
        public string Left { get; set; } = "{0} has left the game";
        public string NameReserved { get; set; } = "The server keeps the name {0} for itself. Write another name above.";
        public string BannedBecause { get; set; } = "The host has banned you: {0}";
        public string KickedBecause { get; set; } = "The host has taken you off the server: {0}";
        public string ServerRestarts { get; set; } = "The server restarts. Connect again in a minute.";
        public string OtherMods { get; set; } = "The host has changed which mods everybody needs. Connect again, and you read whether something is missing.";
        public string AgencyJoined { get; set; } = "You are in the agency \"{0}\" now. Connect again, and the game loads its career.";
        public string MovedToAgency { get; set; } = "The host has moved you to the agency \"{0}\". Connect again, and the game loads its career.";
        public string AgencyLeft { get; set; } = "You have left the agency \"{0}\". Connect again to play in your own.";
        public string AgencyKickedYou { get; set; } = "The agency \"{0}\" has taken you out. Connect again to play in your own.";
        public string AgencyDissolved { get; set; } = "The agency \"{0}\" does not exist any more. Connect again to play in your own.";
    }
}
