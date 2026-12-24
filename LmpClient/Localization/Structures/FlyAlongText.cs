namespace LmpClient.Localization.Structures
{
    /// <summary>
    /// {0} is a player, {1} a kerbal or a craft.
    /// </summary>
    public class FlyAlongText
    {
        public string Title { get; set; } = "Fly along";
        public string Button { get; set; } = "Fly along";
        public string ButtonTooltip { get; set; } = "Go aboard the vessel of this player. Who still builds takes you along at the launch";
        public string Cancel { get; set; } = "Cancel";
        public string Invite { get; set; } = "Invite aboard";
        public string InviteTooltip { get; set; } = "Ask the others to come aboard. While you build: to come along at the launch";
        public string Leave { get; set; } = "Leave the ship";
        public string LeaveTooltip { get; set; } = "Back to the space center. In flight your kerbal stays aboard";

        public string Asked { get; set; } = "You ask {0} to take you along...";
        public string PilotDecides { get; set; } = "{0} decides whether you may come aboard...";
        public string WaitsForLaunch { get; set; } = "You come aboard as soon as the vessel of {0} stands on the launch pad or the runway.";
        public string NotFlying { get; set; } = "{0} does not fly any more.";
        public string NobodyNow { get; set; } = "{0} takes nobody along now.";
        public string VesselMissing { get; set; } = "Your game does not have the vessel of {0}. The log says why it could not be loaded.";
        public string CannotLeave { get; set; } = "Not now: your vessel must stand still or be safe in space before you leave it.";

        public string LeaveCraft { get; set; } = "Your craft is saved as \"{0}\", and it is still there when you come back to the editor.";
        public string LeaveCraftForInvitation { get; set; } = "Your own craft is saved first.";
        public string Go { get; set; } = "Go";
        public string Stay { get; set; } = "Stay here";

        public string YouAre { get; set; } = "You are aboard as {1}. {0} flies.";
        public string YouFly { get; set; } = "{0} is gone. You fly now.";
        public string YouWatch { get; set; } = "You only watch the flight of {0}.";
        public string WatchHasLeft { get; set; } = "You only watch: every kerbal aboard is another player, and nobody gets into a vessel that has left.";
        public string WatchNoSeat { get; set; } = "You only watch: the vessel of {0} has no free seat.";
        public string WatchNoKerbal { get; set; } = "You only watch: every kerbal is in use. Hire one in the astronaut complex.";
        public string WatchPaidCrew { get; set; } = "You only watch: your agency pays for the crew before the launch, so nobody can get in now.";

        public string Invited { get; set; } = "{0} asks you to come aboard \"{1}\".";
        public string InvitedLater { get; set; } = "{0} builds \"{1}\" and asks you to come along at the launch.";
        public string ComeAboard { get; set; } = "Come aboard";
        public string NotNow { get; set; } = "Not now";
        public string InvitationSent { get; set; } = "The others are asked to come aboard.";
        public string NoRoom { get; set; } = "There is no room for a friend: every seat is taken.";
        public string TooFewSeats { get; set; } = "There is no room for a friend yet: the craft needs seats for two.";
        public string StaysHere { get; set; } = "{0} does not come along.";
        public string ComesLater { get; set; } = "{0} comes along at the launch.";

        public string WantsToCome { get; set; } = "{0} wants to come aboard.";
        public string SecondsToAnswer { get; set; } = "{0} s to answer. Without an answer nobody comes.";
        public string TakeAlong { get; set; } = "Take along";
        public string ComesAboard { get; set; } = "{0} comes aboard as {1}.";
        public string OnlyWatches { get; set; } = "{0} comes to watch. There is no free kerbal or seat.";
        public string GotOut { get; set; } = "{0} got out. {1} is back in the astronaut complex.";
        public string AskMe { get; set; } = "Ask me before somebody comes aboard";
    }
}
