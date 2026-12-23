namespace LmpClient.Localization.Structures
{
    /// <summary>
    /// {0} is the folder of the server.
    /// </summary>
    public class HostText
    {
        public string Host { get; set; } = "Host a game";
        public string NoProgram { get; set; } = "Unpack the zip \"Host\" into your KSP folder, so that this file is there:\n{0}\nOr choose the folder where the server is:";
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
        public string Running { get; set; } = "The server runs. It ends when you quit KSP.";
        public string RunsByItself { get; set; } = "A server runs in {0}. It was not started by this game, so stop it in its own window.";
        public string Join { get; set; } = "Join";
        public string Stop { get; set; } = "Stop";
        public string Ended { get; set; } = "The server has ended by itself:";
    }
}
