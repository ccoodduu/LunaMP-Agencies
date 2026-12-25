namespace LmpClient.Localization.Structures
{
    public class ScreenText
    {
        public string CraftUploaded { get; set; } = "The others can download the craft now.";
        public string CraftSaved { get; set; } = "\"{0}\" is in your list of craft now.";
        public string CraftRejected { get; set; } = "'$1' is not a valid craft, so it was not saved.";
        public string ModFileGenerated { get; set; } = "LMPModControl.xml is in your KSP folder. The host puts it into the folder Config of the server.";
        public string SafetyBubble { get; set; } = "The others see your vessel as soon as it leaves the launch site.";
        public string CheckParts { get; set; } = "Who does not have the mods or the DLC of a part in this craft cannot see the craft.";
        public string CannotRecover { get; set; } = "You cannot recover this vessel, because it is not yours.";
        public string CannotTerminate { get; set; } = "You cannot terminate this vessel, because it is not yours.";
        public string SpectatingRemoved { get; set; } = "The vessel that you were aboard is gone.";
        public string WarpDisabled { get; set; } = "This server does not allow warp.";
        public string WaitingSubspace { get; set; } = "No warp yet: the server has not answered.";
        public string CannotWarpWhileSpectating { get; set; } = "Only the pilot can warp.";
        public string ScreenshotInterval { get; set; } = "The next screenshot can be sent $1 seconds after the last one.";
        public string CraftLibraryInterval { get; set; } = "The next craft can be sent or fetched $1 seconds after the last one.";
        public string ScreenshotTaken { get; set; } = "The others can see your screenshot now.";
        public string ImageSaved { get; set; } = "The picture is in GameData/LunaMultiplayer/Screenshots.";
        public string IncreasedInterpolationOffset { get; set; } = "Your interpolation offset was too low for this server and is higher now.";
        public string SackingKerbalsNotAllowed { get; set; } = "This server does not allow you to fire kerbals.";
        public string CannotLoadGames { get; set; } = "A saved game cannot be loaded on a server. {0} saves for everybody, and {1} goes back.";
        public string KerbalNotYours { get; set; } = "Another player uses this kerbal.";
        public string UnsafeToSync { get; set; } = "Not now: your vessel could crash. The options can turn this check off.";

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
        public string VesselNotShown { get; set; } = "\"{0}\" is not shown here, because you do not have its part {1}.";
        public string ResourceMissing { get; set; } = "\"{0}\" has a resource that you do not have: {1}.";
        public string NoCheats { get; set; } = "Cheats are off on this server.";
        public string LeftKey { get; set; } = "left {0}";
        public string RightKey { get; set; } = "right {0}";
        public string HoldToAnswer { get; set; } = "{0} (hold {1})";
    }
}
