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
        public string LeaveTooltip { get; set; } = "Back to the space center. Your kerbal stays aboard when the ship has left";

        public string Asked { get; set; } = "You ask {0} to take you along...";
        public string PilotDecides { get; set; } = "{0} decides whether you may come aboard...";
        public string WaitsForLaunch { get; set; } = "You come aboard as soon as the vessel of {0} stands on the launch pad or the runway.";
        public string ShipIsReady { get; set; } = "The vessel of {0} stands ready for the launch. Come aboard?";
        public string LeftWithoutYou { get; set; } = "{0} is in flight already, so you do not wait any longer. With the button you can still go along.";
        public string BuilderLeft { get; set; } = "{0} has left the game, so you do not wait any longer.";
        public string LaunchesAlone { get; set; } = "You launch a vessel of your own, so you do not wait for {0} any longer.";
        public string NotFlying { get; set; } = "{0} does not fly any more.";
        public string NobodyNow { get; set; } = "{0} takes nobody along now.";
        public string VesselMissing { get; set; } = "Your game cannot show the vessel of {0}. One of its parts is probably from a mod that you do not have.";
        public string CannotLeave { get; set; } = "Not now: your vessel must stand still or be in orbit before you leave it.";

        public string LeaveCraft { get; set; } = "Your craft is saved as \"{0}\", and it is still there when you come back to the editor.";
        public string LeaveCraftForInvitation { get; set; } = "Your own craft is saved first.";
        public string Go { get; set; } = "Go";
        public string Stay { get; set; } = "Stay here";

        public string YouAre { get; set; } = "You are aboard as {1}. {0} flies.";
        public string YouFly { get; set; } = "{0} is gone. You fly now.";
        public string WatchOtherAgency { get; set; } = "You only watch, because this vessel belongs to another agency.";
        public string WatchNoAnswer { get; set; } = "You only watch, because the game of {0} did not answer.";
        public string WatchTooLate { get; set; } = "You only watch, because the vessel left before your kerbal had a seat.";
        public string WatchHasLeft { get; set; } = "You only watch. Nobody can get into a vessel that has left, and the kerbals aboard are all taken.";
        public string WatchNoSeat { get; set; } = "You only watch, because the vessel has no free seat.";
        public string WatchNoKerbal { get; set; } = "You only watch, because every kerbal is in use. Hire one in the astronaut complex.";
        public string WatchPaidCrew { get; set; } = "You only watch, because your agency pays for the crew before the launch, so nobody can get in now.";

        public string Invited { get; set; } = "{0} asks you to come aboard \"{1}\".";
        public string InvitedLater { get; set; } = "{0} builds \"{1}\" and asks you to come along at the launch.";
        public string ComeAboard { get; set; } = "Come aboard";
        public string NotNow { get; set; } = "Not now";
        public string InvitationSent { get; set; } = "The others are asked to come aboard.";
        public string NoRoom { get; set; } = "There is no room for a friend, because every seat is taken.";
        public string NoRoomInFlight { get; set; } = "Nobody can come aboard now: the vessel has left, and the kerbals aboard are all taken.";
        public string NoRoomPaidCrew { get; set; } = "Nobody can get in now, because your agency pays for the crew before the launch.";
        public string TooFewSeats { get; set; } = "There is no room for a friend yet: the craft needs seats for two.";
        public string StaysHere { get; set; } = "{0} does not come along.";
        public string ComesLater { get; set; } = "{0} comes along at the launch.";

        public string WantsToCome { get; set; } = "{0} wants to come aboard.";
        public string SecondsToAnswer { get; set; } = "{0} s to answer. Without an answer nobody comes.";
        public string TakeAlong { get; set; } = "Take along";
        public string ComesAboard { get; set; } = "{0} comes aboard as {1}.";
        public string OnlyWatches { get; set; } = "{0} only comes to watch. No kerbal or seat is free.";
        public string GotOut { get; set; } = "{0} got out. {1} is back in the astronaut complex.";
        public string AskMe { get; set; } = "Ask me before somebody comes aboard";
    }
}
