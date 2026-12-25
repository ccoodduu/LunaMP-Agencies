namespace LmpClient.Localization.Structures
{
    public class ScreenText
    {
        public string CraftUploaded { get; set; } = "Craft uploaded!";
        public string CraftSaved { get; set; } = "Craft saved!";
        public string CraftRejected { get; set; } = "Craft '$1' was rejected because it is not a valid craft file.";
        public string ModFileGenerated { get; set; } = "LMPModControl.xml file generated in your KSP folder";
        public string Disconected { get; set; } = "You have been disconnected!";
        public string Spectating { get; set; } = "This vessel is being controlled by";
        public string SafetyBubble { get; set; } = "Remember!! While you're inside the safety bubble you won't be seen by other players!!";
        public string CheckParts { get; set; } = "If you use mod or DLC parts that other players don't have you won't be seen by them!";
        public string CannotRecover { get; set; } = "Cannot recover vessel, the vessel is not yours.";
        public string CannotTerminate { get; set; } = "Cannot terminate vessel, the vessel is not yours.";
        public string SpectatingRemoved { get; set; } = "The vessel you were spectating was removed";
        public string WarpDisabled { get; set; } = "Cannot warp, warping is disabled on this server";
        public string WaitingSubspace { get; set; } = "Cannot warp, waiting subspace id from the server";
        public string CannotWarpWhileSpectating { get; set; } = "Cannot warp while spectating";
        public string ScreenshotInterval { get; set; } = "Interval between screenshots is $1 seconds. Cannot upload the screenshot at this moment";
        public string CraftLibraryInterval { get; set; } = "Interval between craft library requests is $1 seconds. Cannot process the request at this moment";
        public string ScreenshotTaken { get; set; } = "Screenshot uploaded!";
        public string ImageSaved { get; set; } = "Image saved to GameData/LunaMultiplayer/Screenshots";
        public string IncreasedInterpolationOffset { get; set; } = "Warning! Your interpolation offset has been increased as it was too low for this server";
        public string SackingKerbalsNotAllowed { get; set; } = "This server does not allow firing kerbals";
        public string CannotLoadGames { get; set; } = "LMP does not allow loading savegames";
        public string KerbalNotYours { get; set; } = "Another player is using this kerbal";
        public string UnsafeToSync { get; set; } = "Cannot sync while in unstable orbit or spectating as you might crash! You can turn off this check in settings";

        public string EveryKerbalInUse { get; set; } = "Every kerbal is in use. Hire one in the Astronaut Complex.";
        public string NoKerbalFromServer { get; set; } = "The server did not answer. Try again.";
        public string OtherKerbalComes { get; set; } = "{0} is on the way with another player. {1} comes instead.";
        public string KerbalIsAway { get; set; } = "{0} is on the way with another player, and nobody else can come. The seat stays empty.";
        public string NobodyLeftToFly { get; set; } = "No launch: the crew is on the way with another player, and nobody else is at home. Hire somebody in the Astronaut Complex.";
        public string PlansManeuver { get; set; } = "{0} plans a maneuver";

        public string RoverInUse { get; set; } = "Your rover is in use.";
        public string RoverTooClose { get; set; } = "Too close to the launch pad or the runway. The others would not see a rover here.";
        public string NoRoomForRover { get; set; } = "There is no room for a rover here.";
        public string RoverIsMissing { get; set; } = "KSP's Prospector Rover is missing, or one of its parts.";
        public string RoverCosts { get; set; } = "A rover costs {0:N0} funds.";
        public string RoverOf { get; set; } = "Rover of {0}";
        public string KerbalNotSeen { get; set; } = "The server did not accept the kerbal, so the others do not see it: {0}";
        public string KerbalCannotBoard { get; set; } = "The server did not accept this kerbal, so it cannot go aboard. Recover it.";
        public string BaseNeedsMod { get; set; } = "The base {0} needs the mod Kerbal Konstructs, which is missing in your game. You see the craft that stand there, but you cannot fly them.";
        public string LeftInTheGround { get; set; } = "The player who left this craft does not have the base. Go to the space center and fly it from the tracking station, then it stands on the ground.";
        public string BaseIsMissing { get; set; } = "The base {0} is missing in your game. You see the craft that stand there, but you cannot fly them.";
        public string ParachuteNotYours { get; set; } = "Only the player who has this craft can pack its parachute.";
    }
}
