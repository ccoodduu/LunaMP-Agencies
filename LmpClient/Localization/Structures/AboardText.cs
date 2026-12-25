namespace LmpClient.Localization.Structures
{
    /// <summary>
    /// {0} is a player or a kerbal, and in the texts about a role also the role: Engineer or Navigator.
    /// </summary>
    public class AboardText
    {
        public string CoPilot { get; set; } = "Co-pilot";
        public string AsksForControls { get; set; } = "{0} asks for the controls.";
        public string AsksForRole { get; set; } = "{0} asks to be the {1}.";
        public string WillFly { get; set; } = "{1} s to answer. Without an answer {0} flies. Touch any key and nothing changes.";
        public string WillHaveRole { get; set; } = "{1} s to answer. Without an answer {0} is the {2}. Touch any key and nothing changes.";
        public string NothingChanges { get; set; } = "{0} s to answer. Without an answer nothing changes, because you are flying.";
        public string Give { get; set; } = "Give";
        public string Keep { get; set; } = "Keep";
        public string ControlsWereGiven { get; set; } = "{0} asked for the controls, and you did not answer. It is so now.";
        public string RoleWasGiven { get; set; } = "{0} asked to be the {1}, and you did not answer. It is so now.";

        public string YouAskedForControls { get; set; } = "You asked {0} for the controls: {1} s to answer.";
        public string YouAskedForRole { get; set; } = "You asked {0} to be the {1}: {2} s to answer.";
        public string IsFlying { get; set; } = "{0} did not answer, but is flying.";
        public string ControlsRefused { get; set; } = "The pilot does not give you the controls.";
        public string RoleRefused { get; set; } = "The pilot does not make you the {0}.";
        public string YouHaveControls { get; set; } = "You have the controls.";
        public string OtherHasControls { get; set; } = "{0} has the controls now.";
        public string NoAnswer { get; set; } = "The game of {0} does not answer.";

        public string Engineer { get; set; } = "engineer";
        public string Navigator { get; set; } = "navigator";
        public string YouAreEngineer { get; set; } = "You are the engineer: stages, action groups, gear, lights and the menus of the parts work for you.";
        public string YouAreNavigator { get; set; } = "You are the navigator: maneuvers, the target and faster time work for you.";
        public string RoleEnds { get; set; } = "You are not the {0} any more.";
        public string EngineerHasStages { get; set; } = "{0} is the engineer. Take the role back to drop the stages yourself.";
        public string YouSawOtherStages { get; set; } = "Nothing was dropped, because {0} has other stages. You see them now, so press again.";
        public string EngineerSeesOtherStages { get; set; } = "{0} sees other stages, so nothing was dropped.";
        public string NextStage { get; set; } = "{0}: next stage";

        public string OtherPlayer { get; set; } = "{0} is another player.";
        public string CannotBe { get; set; } = "You cannot be {0}.";
        public string PilotSendsOutside { get; set; } = "Only the pilot can send {0} outside.";
        public string PilotSendsToPart { get; set; } = "Only the pilot can send {0} to another part.";
        public string PartLeft { get; set; } = "{0} is in the part that left. You follow when it is {1} m away.";
        public string PilotFlies { get; set; } = "{0} flies this vessel.";
        public string PilotFliesAsk { get; set; } = "{0} flies. You can ask for the controls in the window of Luna Multiplayer.";
    }
}
