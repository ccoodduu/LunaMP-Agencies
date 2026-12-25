namespace LmpClient.Localization.Structures
{
    public class DisclaimerDialogText
    {
        public string Text { get; set; } = "To play together, Luna Multiplayer sends this about you to the server that you join, and to the computers with the list of public servers:\n\n- your player name\n- a text that stands for your computer, so that a server knows you again\n- your internet address, which the server writes into its log\n\nThe other players get what you write, say and build in the game. Luna Multiplayer also asks public time servers for the time and GitHub for updates. The KSP add-on rules want you to agree to this first.";

        public string Title { get; set; } = "Luna Multiplayer - before you begin";
        public string Accept { get; set; } = "I agree";
        public string Decline { get; set; } = "No, play alone";
    }
}
