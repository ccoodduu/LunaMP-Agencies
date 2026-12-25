namespace LmpClient.Localization.Structures
{
    /// <summary>
    /// The window that a player sees at the first join. {0} is a name, a list of names or a key
    /// </summary>
    public class WelcomeText
    {
        public string Title { get; set; } = "Welcome";
        public string TogetherWith { get; set; } = "You and {0} are in the same agency, \"{1}\". You share funds, science, buildings and vessels.";
        public string Shared { get; set; } = "You are in the agency \"{0}\". Everybody in it shares funds, science, buildings and vessels.";
        public string Who { get; set; } = "The window \"Luna Multiplayer\" shows who is here and what they do. The LMP button in KSP's bar opens and closes it.";
        public string Walk { get; set; } = "\"Walk around\" puts you on foot at the space center. At a door, {0} takes you into the building.";
        public string Build { get; set; } = "In the VAB and the SPH, \"Build together\" lets the others build on your craft with you.";
        public string FlyAlong { get; set; } = "\"Fly along\" beside the name of a player takes you aboard the vessel.";
        public string Warp { get; set; } = "Warp as always with the keys \"{0}\" and \"{1}\". Time is the same for everybody, so the others are asked first.";
        public string Answer { get; set; } = "When somebody asks you something, answer with the mouse, or hold {0} for yes and {1} for no.";
        public string Save { get; set; } = "{0} saves the game for everybody. Hold {1} to go back to that moment together.";
        public string Talk { get; set; } = "Write in the chat, or turn on voice and hold {0} to talk.";
        public string Again { get; set; } = "The button \"Help\" shows this again.";
        public string Start { get; set; } = "Let's go";
    }
}
