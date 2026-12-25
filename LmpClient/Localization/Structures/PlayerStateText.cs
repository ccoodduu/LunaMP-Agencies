namespace LmpClient.Localization.Structures
{
    /// <summary>
    /// What a player does, in the list of players. {0} is a planet or moon, or a player
    /// </summary>
    public class PlayerStateText
    {
        public string Syncing { get; set; } = "is joining";
        public string SpaceCenter { get; set; } = "at the space center";
        public string TrackingStation { get; set; } = "in the tracking station";
        public string BuildingVab { get; set; } = "builds in the VAB";
        public string BuildingSph { get; set; } = "builds in the SPH";
        public string MissionControl { get; set; } = "in mission control";
        public string AstronautComplex { get; set; } = "in the astronaut complex";
        public string Administration { get; set; } = "in the administration";
        public string Research { get; set; } = "in research and development";
        public string Launching { get; set; } = "ready for the launch";
        public string SafetyBubble { get; set; } = "close to the launch site";
        public string Flying { get; set; } = "flies above {0}";
        public string Ascending { get; set; } = "climbs from {0}";
        public string Descending { get; set; } = "falls towards {0}";
        public string Orbiting { get; set; } = "orbits {0}";
        public string Escaping { get; set; } = "leaves {0}";
        public string Encountering { get; set; } = "comes to {0}";
        public string Landed { get; set; } = "landed on {0}";
        public string Splashed { get; set; } = "swims on {0}";
        public string Docked { get; set; } = "docked at {0}";
        public string WaitingControl { get; set; } = "waits for the controls";
        public string Spectating { get; set; } = "flies along with {0}";
    }
}
