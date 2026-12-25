namespace LmpClient.Localization.Structures
{
    /// <summary>
    /// {0} is the folder of the server, {1} the code with which it ended. NotDownloaded has the name of the zip before the folder,
    /// and in ServerName it is the player.
    /// </summary>
    public class HostText
    {
        public string Host { get; set; } = "Host a game";
        public string NoProgram { get; set; } = "Or unpack the zip \"Host\" into your KSP folder, so that this file is there:\n{0}";
        public string Download { get; set; } = "Download the server (38 MB)";
        public string OtherFolder { get; set; } = "Or the folder where the server is:";
        public string NewGame { get; set; } = "A new game:";
        public string SharedBase { get; set; } = "Shared base";
        public string SharedBaseMeans { get; set; } = "Everybody plays one career together.";
        public string Bases { get; set; } = "Own bases";
        public string BasesMeans { get; set; } = "Friendly neighbours, each with an own career.";
        public string Rivals { get; set; } = "Rivals";
        public string RivalsMeans { get; set; } = "Like own bases, but others are hidden until you detect them.";
        public string Password { get; set; } = "Password (may be empty):";
        public string GoesOn { get; set; } = "The game in {0} goes on.";
        public string Start { get; set; } = "Start";
        public string Starting { get; set; } = "The server is starting...";
        public string Stopping { get; set; } = "The server saves and ends...";
        public string Running { get; set; } = "The server runs until you quit KSP. Friends join through Steam, or with your internet address and the port {0}.";
        public string RunsByItself { get; set; } = "A server runs in {0}. It was not started by this game, so stop it in its own window.";
        public string Join { get; set; } = "Join";
        public string Stop { get; set; } = "Stop";
        public string TakesLong { get; set; } = "That takes long. Look at the window of the server.";
        public string NotStarted { get; set; } = "The server does not start:";
        public string Ended { get; set; } = "The server has ended by itself:";
        public string EndedWithCode { get; set; } = "The server has ended with the code {1}. The files in {0}\\logs may say why.";
        public string Silent { get; set; } = "The server in {0} does not say how far it is. It may be an older one. Look at its window.";
        public string OlderServer { get; set; } = "The server in {0} is of an older version than this game. Your game and your settings there stay.";
        public string NewerServer { get; set; } = "The server in {0} is of a newer version than this game. Update the game.";
        public string Update { get; set; } = "Update the server";
        public string Updating { get; set; } = "The server is being downloaded and installed...";
        public string NotDownloaded { get; set; } = "The new server could not be downloaded. Get {0} where you got this mod, and put the files from its folder LunaMultiplayerServer over those in {1}.";
        public string NotUpdated { get; set; } = "The server was not installed:";

        public string ServerName { get; set; } = "{0}'s server";

        public string NotStartedByWindows { get; set; } = "Windows does not start {0}";
    }
}
