using System;

namespace LmpCommon.Eva
{
    /// <summary>
    /// What a kerbal on EVA does, as its owner sees it. The values are sent over the network.
    /// </summary>
    public enum EvaPose : byte
    {
        Idle = 0,
        IdleA = 1,
        IdleB = 2,
        IdleC = 3,
        IdleD = 4,
        IdleF = 5,
        IdleG = 6,
        IdleI = 7,
        Float = 8,
        WalkForward = 9,
        WalkBack = 10,
        StrafeLeft = 11,
        StrafeRight = 12,
        Run = 13,
        TurnLeft = 14,
        TurnRight = 15,
        LowGravityWalk = 16,
        JumpStill = 17,
        JumpForward = 18,
        LandStill = 19,
        LandForward = 20,
        StandUpFaceUp = 21,
        StandUpFaceDown = 22,
        SwimIdle = 23,
        SwimForward = 24,
        SwimUpFaceUp = 25,
        SwimUpFaceDown = 26,
        LadderGrabGrounded = 27,
        LadderGrabFloating = 28,
        LadderIdle = 29,
        LadderClimb = 30,
        LadderDescend = 31,
        Clamber = 32,
        PlantFlag = 33,
        Parachute = 34,
        Weld = 35,
        WeldFloating = 36,
        ControlPanelA = 37,
        ControlPanelB = 38,
        ControlPanelC = 39,
        RockSample = 40,
        Golf = 41,
        Banana = 42,
        Wingnut = 43,
    }

    [Flags]
    public enum EvaGear : byte
    {
        None = 0,
        Jetpack = 1,
        Lamp = 2,
        Helmet = 4,
        NeckRing = 8,
        VisorDown = 16,
    }

    /// <summary>
    /// The direction in which the jetpack pushes, seen from the kerbal.
    /// </summary>
    [Flags]
    public enum EvaThrust : byte
    {
        None = 0,
        Right = 1,
        Left = 2,
        Up = 4,
        Down = 8,
        Forward = 16,
        Back = 32,
    }

    /// <summary>
    /// How a kerbal on EVA looks: everything the other players need to show it the same way.
    /// </summary>
    public struct EvaLook : IEquatable<EvaLook>
    {
        public const byte NormalSpeed = 100;

        public EvaPose Pose;
        public EvaGear Gear;
        public EvaThrust Thrust;

        /// <summary>Percent of a side step mixed into the pose; negative is to the left.</summary>
        public sbyte SideStep;

        /// <summary>Speed of the animation in percent. Below <see cref="NormalSpeed"/> for the long steps in low gravity.</summary>
        public byte Speed;

        public bool Has(EvaGear gear) => (Gear & gear) == gear;

        public bool Equals(EvaLook other) => Pose == other.Pose && Gear == other.Gear && Thrust == other.Thrust
                                             && SideStep == other.SideStep && Speed == other.Speed;

        public override bool Equals(object other) => other is EvaLook look && Equals(look);

        public override int GetHashCode() => (int)Pose | (int)Gear << 8 | (int)Thrust << 16 | Speed << 24 ^ SideStep;

        public override string ToString() => $"{Pose} {Gear} {Thrust} side {SideStep}% speed {Speed}%";
    }
}
