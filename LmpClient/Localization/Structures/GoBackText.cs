namespace LmpClient.Localization.Structures
{
    /// <summary>
    /// {0} is one or more players, {1} how long ago and {2} the place in time in the words of the server, or {0} and {1} are the keys.
    /// </summary>
    public class GoBackText
    {
        public string Title { get; set; } = "Go back";
        public string YouWant { get; set; } = "You want to go back {1}, to the {2}. Everything since then is lost for everybody.";
        public string Wants { get; set; } = "{0} wants to go back {1}, to the {2}. Everything since then is lost for everybody.";
        public string YouWantRevert { get; set; } = "You want to go back {1}, to before the {2}. Everything since then is lost for everybody.";
        public string WantsRevertTo { get; set; } = "{0} wants to go back {1}, to before the {2}. Everything since then is lost for everybody.";
        public string Seconds { get; set; } = "{0} seconds";
        public string Minutes { get; set; } = "{0} minutes";
        public string WaitingFor { get; set; } = "Waiting for {0}";
        public string GoBack { get; set; } = "Go back";
        public string Accept { get; set; } = "Accept";
        public string Decline { get; set; } = "Decline";
        public string Cancel { get; set; } = "Cancel";

        public string EverybodyGoesBack { get; set; } = "Everybody goes back. {0}...";
        public string Leaving { get; set; } = "Leaving";
        public string Connecting { get; set; } = "Waiting for the server";
        public string Joining { get; set; } = "Joining again";
        public string Returning { get; set; } = "Returning to your place";
        public string GiveUp { get; set; } = "Stop this";
        public string ClockStandsStill { get; set; } = "The clock stands still until everybody is back. Waiting for {0}";
        public string GoOn { get; set; } = "Go on without them";
        public string NotJoined { get; set; } = "Could not join again by itself";
        public string NoVessel { get; set; } = "Your vessel is not there. The log says why it did not load.";
        public string CraftSaved { get; set; } = "Your craft is saved as \"{0}\"";
        public string UnfinishedName { get; set; } = "Unfinished {0}";

        public string HoldKey { get; set; } = "Hold {0} to go back to the last quicksave";
        public string WantsLast { get; set; } = "{0} wants to go back to the last quicksave";
        public string WantsRevert { get; set; } = "{0} wants to revert a launch";
        public string YouSaved { get; set; } = "You saved the game for everybody. Hold {1} to come back here.";
        public string Saved { get; set; } = "{0} saved the game for everybody. Hold {1} to come back here.";
        public string NotSaved { get; set; } = "The server could not save the game";
        public string TooSoon { get; set; } = "The game was saved a moment ago";
        public string NoQuicksave { get; set; } = "There is no quicksave yet. {0} makes one.";
        public string Declined { get; set; } = "{0} does not want to go back";
        public string NoAnswer { get; set; } = "Nobody goes back: no answer from {0}";
        public string Withdrawn { get; set; } = "{0} does not want to go back any more";
        public string SomebodyAway { get; set; } = "Only the host can go back now. Not here, but played since then: {0}";
        public string NoLaunch { get; set; } = "The server has no save from before this launch. Its window may say why.";
        public string OtherQuestion { get; set; } = "Not now. The window has another question.";
        public string NotPossible { get; set; } = "The server cannot go back. Its window says why.";
    }
}
