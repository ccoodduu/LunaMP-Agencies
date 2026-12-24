namespace LmpClient.Localization.Structures
{
    /// <summary>
    /// {0} is the player who wants to warp, {1} the rate and {2} the time to the target, or {0} is one or more players, and {1} and {2} are the keys.
    /// </summary>
    public class WarpTogetherText
    {
        public string Title { get; set; } = "Warp together";
        public string YouWant { get; set; } = "You want to warp at {1:0}x";
        public string YouWantFor { get; set; } = "You want to warp at {1:0}x for {2}";
        public string Wants { get; set; } = "{0} wants to warp at {1:0}x";
        public string WantsFor { get; set; } = "{0} wants to warp at {1:0}x for {2}";
        public string YouWantFasterTime { get; set; } = "You want time to run {1:0}x as fast for everybody. Flying goes on";
        public string WantsFasterTime { get; set; } = "{0} wants time to run {1:0}x as fast for everybody. Flying goes on";
        public string WaitingFor { get; set; } = "Waiting for {0}";
        public string Accept { get; set; } = "Accept";
        public string Decline { get; set; } = "Decline";
        public string Cancel { get; set; } = "Cancel";

        public string Warping { get; set; } = "Everybody warps at {0:0}x.";
        public string TimeRuns { get; set; } = "Time runs {0:0}x as fast.";
        public string YouSetRate { get; set; } = "You set the rate.";
        public string SetsRate { get; set; } = "{0} sets the rate.";
        public string CannotSimulate { get; set; } = "That computer cannot simulate faster.";
        public string CannotWarp { get; set; } = "The warp goes on when this vessel can: no atmosphere, engine off, no ladder.";
        public string Stop { get; set; } = "Stop for all";

        public string StopFirst { get; set; } = "Stop this warp first";
        public string AsksForWarp { get; set; } = "{0} wants to warp. Press {1} to accept or {2} to decline.";
        public string AsksForFasterTime { get; set; } = "{0} wants time to run faster. Press {1} to accept or {2} to decline.";
        public string Declined { get; set; } = "{0} does not want to warp now";
        public string NoAnswer { get; set; } = "No warp: no answer from {0}";
        public string Withdrawn { get; set; } = "{0} took back the warp";
        public string Stopped { get; set; } = "{0} stopped the warp";
        public string Arrived { get; set; } = "The warp has reached its target";
        public string EverybodyIsBack { get; set; } = "Everybody is back";
        public string RunsWithout { get; set; } = "The clock runs again without {0}";
    }
}
