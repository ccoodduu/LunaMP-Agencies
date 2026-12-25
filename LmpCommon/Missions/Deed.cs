using System;

namespace LmpCommon.Missions
{
    /// <summary>
    /// What a flight can do for one of the first missions. "Together" means with two players aboard.
    /// </summary>
    [Flags]
    public enum Deed
    {
        None = 0,
        BothOnFoot = 1 << 0,
        DriveTogether = 1 << 1,
        LaunchTogether = 1 << 2,
        High = 1 << 3,
        VeryHigh = 1 << 4,
        SpaceTogether = 1 << 5,
        OrbitTogether = 1 << 6,
        GoOutside = 1 << 7,
        GetIn = 1 << 8,
        TwoShips = 1 << 9,
        Dock = 1 << 10,
        ChangeShip = 1 << 11,
        StationInOrbit = 1 << 12,
        DockToStation = 1 << 13,
        StationTogether = 1 << 14,
        MunTogether = 1 << 15,
        OrbitMun = 1 << 16,
        LandOnMunTogether = 1 << 17,
        WalkOnMun = 1 << 18,
        FlagOnMun = 1 << 19,
        /// <summary>A kerbal who did the step named with it stands or swims on Kerbin again</summary>
        ComeHome = 1 << 20,
        /// <summary>Science for the first ready ship. A game says so itself, because the server does not know the technologies</summary>
        FirstScience = 1 << 21,
    }
}
