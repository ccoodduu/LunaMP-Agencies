using System;
using System.Collections.Generic;

namespace LmpCommon.Eva
{
    /// <summary>
    /// What decides the pose besides the state of KSP's kerbal state machine.
    /// </summary>
    public struct EvaMotion
    {
        /// <summary>How much the kerbal wants to walk forward (1) or back (-1), seen from the kerbal.</summary>
        public float Forward;
        /// <summary>How much the kerbal wants to walk to the right (1) or left (-1), seen from the kerbal.</summary>
        public float Right;
        /// <summary>Degrees to the heading the kerbal turns to; positive is to the right.</summary>
        public float Turn;
        public double HorizontalSpeed;
        public bool OnSurface;
        public bool Splashed;
        /// <summary>Only matters for a kerbal that lies down.</summary>
        public bool FaceUp;
        /// <summary>Which of the random idle or control panel animations KSP picked.</summary>
        public int Variant;
    }

    /// <summary>
    /// How to play a pose with KSP's animations, with the same values as KSP.
    /// </summary>
    public sealed class EvaClip
    {
        /// <summary>Name of the field in KSP's KerbalAnimationManager.</summary>
        public string Field { get; }
        public float FadeSeconds { get; }
        /// <summary>Where a movement that plays once starts; null for a loop. Below zero it waits.</summary>
        public float? StartSeconds { get; }
        /// <summary>Also stops movements that would play over this one, such as getting up.</summary>
        public bool StopsOthers { get; }
        /// <summary>The movement plays to its end over the next pose, like bending the knees after a jump.</summary>
        public bool RunsOut { get; }

        internal EvaClip(string field, float fadeSeconds = 0.2f, float? startSeconds = null, bool stopsOthers = false, bool runsOut = false)
        {
            Field = field;
            FadeSeconds = fadeSeconds;
            StartSeconds = startSeconds;
            StopsOthers = stopsOthers;
            RunsOut = runsOut;
        }

        internal static EvaClip Movement(string field, float fadeSeconds = 0.2f, float startSeconds = 0, bool stopsOthers = false) =>
            new EvaClip(field, fadeSeconds, startSeconds, stopsOthers, true);
    }

    /// <summary>
    /// Translates the state of KSP's kerbal state machine into a pose, and a pose into an animation. The state machine of
    /// another player's kerbal does not run, so nothing else picks its animation.
    /// </summary>
    public static class EvaPoses
    {
        private const float Threshold = 0.01f;

        private static readonly EvaPose[] RandomIdle =
            { EvaPose.IdleA, EvaPose.IdleB, EvaPose.IdleC, EvaPose.IdleD, EvaPose.IdleF, EvaPose.IdleG, EvaPose.IdleI };

        private static readonly Dictionary<EvaPose, EvaClip> Clips = new Dictionary<EvaPose, EvaClip>
        {
            [EvaPose.Idle] = new EvaClip("idle"),
            [EvaPose.IdleA] = new EvaClip("idle_a", startSeconds: 0, stopsOthers: true),
            [EvaPose.IdleB] = new EvaClip("idle_b", startSeconds: 0, stopsOthers: true),
            [EvaPose.IdleC] = new EvaClip("idle_c", startSeconds: 0, stopsOthers: true),
            [EvaPose.IdleD] = new EvaClip("idle_d", startSeconds: 0, stopsOthers: true),
            [EvaPose.IdleF] = new EvaClip("idle_f", startSeconds: 0, stopsOthers: true),
            [EvaPose.IdleG] = new EvaClip("idle_g", startSeconds: 0, stopsOthers: true),
            [EvaPose.IdleI] = new EvaClip("idle_i", startSeconds: 0, stopsOthers: true),
            [EvaPose.Float] = new EvaClip("suspendedIdle", 1.2f),
            [EvaPose.WalkForward] = new EvaClip("walkFwd"),
            [EvaPose.WalkBack] = new EvaClip("walkBack"),
            [EvaPose.StrafeLeft] = new EvaClip("strafeLeft"),
            [EvaPose.StrafeRight] = new EvaClip("strafeRight"),
            [EvaPose.Run] = new EvaClip("run"),
            [EvaPose.TurnLeft] = new EvaClip("turnLeft", 0.3f),
            [EvaPose.TurnRight] = new EvaClip("turnRight", 0.3f),
            [EvaPose.LowGravityWalk] = new EvaClip("walkLowGee", 0.4f),
            [EvaPose.JumpStill] = EvaClip.Movement("JumpStillStart", startSeconds: -0.2f, stopsOthers: true),
            [EvaPose.JumpForward] = EvaClip.Movement("JumpFwdStart", startSeconds: 0.2f, stopsOthers: true),
            [EvaPose.LandStill] = EvaClip.Movement("JumpStillEnd", startSeconds: 0.1f),
            [EvaPose.LandForward] = EvaClip.Movement("JumpFwdEnd", startSeconds: 0.3f),
            [EvaPose.StandUpFaceUp] = EvaClip.Movement("standUpFaceUp", 0.5f),
            [EvaPose.StandUpFaceDown] = EvaClip.Movement("standUpFaceDown", 0.5f),
            [EvaPose.SwimIdle] = new EvaClip("swimIdle", 0.5f),
            [EvaPose.SwimForward] = new EvaClip("swimFwd", 0.3f),
            [EvaPose.SwimUpFaceUp] = EvaClip.Movement("swimUpFaceUp", 0.5f),
            [EvaPose.SwimUpFaceDown] = EvaClip.Movement("swimUpFaceDown", 0.5f),
            [EvaPose.LadderGrabGrounded] = new EvaClip("ladderGrabGrounded", startSeconds: 0, stopsOthers: true),
            [EvaPose.LadderGrabFloating] = new EvaClip("ladderGrabSuspended", startSeconds: 0, stopsOthers: true),
            [EvaPose.LadderIdle] = new EvaClip("ladderIdle", stopsOthers: true),
            [EvaPose.LadderClimb] = new EvaClip("ladderClimb", stopsOthers: true),
            [EvaPose.LadderDescend] = new EvaClip("ladderDescend", stopsOthers: true),
            [EvaPose.Clamber] = new EvaClip("clamber", 0.05f, startSeconds: 0),
            [EvaPose.PlantFlag] = EvaClip.Movement("flagPlant", stopsOthers: true),
            [EvaPose.Parachute] = new EvaClip("chuteIdle", 1.2f, stopsOthers: true),
            [EvaPose.Weld] = new EvaClip("weld", startSeconds: 0),
            [EvaPose.WeldFloating] = new EvaClip("weldSuspended", startSeconds: 0),
            [EvaPose.ControlPanelA] = EvaClip.Movement("controlpanel_a", stopsOthers: true),
            [EvaPose.ControlPanelB] = EvaClip.Movement("controlpanel_b", stopsOthers: true),
            [EvaPose.ControlPanelC] = EvaClip.Movement("controlpanel_c", stopsOthers: true),
            [EvaPose.RockSample] = EvaClip.Movement("rockSample", stopsOthers: true),
            [EvaPose.Golf] = EvaClip.Movement("playingGolf", stopsOthers: true),
            [EvaPose.Banana] = EvaClip.Movement("smashBanana", stopsOthers: true),
            [EvaPose.Wingnut] = EvaClip.Movement("spinWingnut", stopsOthers: true),
        };

        /// <summary>A pose from a newer version shows as <see cref="EvaPose.Idle"/>.</summary>
        public static EvaClip ClipOf(EvaPose pose) => Clips.TryGetValue(pose, out var clip) ? clip : Clips[EvaPose.Idle];

        /// <summary>
        /// In these states the pose follows the keys. In every other state KSP picks an animation once, on entering it.
        /// </summary>
        public static bool FollowsKeys(string state)
        {
            switch (state)
            {
                case "Walk (FPS)":
                case "Run (FPS)":
                case "Low G Bound (Grounded - FPS)":
                    return true;
                default:
                    return false;
            }
        }

        public static EvaPose FromState(string state, in EvaMotion motion)
        {
            switch (state)
            {
                case "Idle (Grounded)":
                    return EvaPose.Idle;
                case "Idle_b (Grounded)":
                    return motion.Variant >= 0 && motion.Variant < RandomIdle.Length ? RandomIdle[motion.Variant] : EvaPose.Idle;
                case "Walk (Arcade)":
                    return EvaPose.WalkForward;
                case "Walk (FPS)":
                    return Direction(motion, EvaPose.WalkForward);
                case "Run (Arcade)":
                    return EvaPose.Run;
                case "Run (FPS)":
                    return Direction(motion, EvaPose.Run);
                case "Low G Bound (Grounded - Arcade)":
                    return EvaPose.LowGravityWalk;
                case "Low G Bound (Grounded - FPS)":
                    return Direction(motion, EvaPose.LowGravityWalk);
                case "Turn to Heading":
                case "Flag-plant Terrain Acquire":
                case "Weld Turn to face Part":
                    return !motion.OnSurface ? EvaPose.Float : motion.Turn > 0 ? EvaPose.TurnRight : EvaPose.TurnLeft;
                case "Jumping":
                    return motion.HorizontalSpeed < 0.2 ? EvaPose.JumpStill : EvaPose.JumpForward;
                case "Landing":
                    return motion.HorizontalSpeed < 0.1 ? EvaPose.LandStill : EvaPose.LandForward;
                case "Recover":
                    if (motion.OnSurface) return motion.FaceUp ? EvaPose.StandUpFaceUp : EvaPose.StandUpFaceDown;
                    if (motion.Splashed) return motion.FaceUp ? EvaPose.SwimUpFaceUp : EvaPose.SwimUpFaceDown;
                    return EvaPose.Float;
                case "Swim (Idle)":
                    return EvaPose.SwimIdle;
                case "Swim (fwd)":
                    return EvaPose.SwimForward;
                case "Ladder (Acquire)":
                    return motion.OnSurface ? EvaPose.LadderGrabGrounded : EvaPose.LadderGrabFloating;
                case "Ladder (Idle)":
                case "Ladder (Lean)":
                case "Ladder (Pushoff)":
                case "Ladder (End Reached)":
                    return EvaPose.LadderIdle;
                case "Ladder (Climb)":
                    return EvaPose.LadderClimb;
                case "Ladder (Descend)":
                    return EvaPose.LadderDescend;
                case "Clamber (P1)":
                case "Clamber (P2)":
                case "Clamber (P3)":
                    return EvaPose.Clamber;
                case "Planting Flag":
                    return EvaPose.PlantFlag;
                case "Fully Deployed Parachute":
                    return EvaPose.Parachute;
                case "Welding part":
                    return motion.OnSurface ? EvaPose.Weld : EvaPose.WeldFloating;
                case "Control Panel Identified":
                    return motion.Variant == 1 ? EvaPose.ControlPanelB : motion.Variant == 2 ? EvaPose.ControlPanelC : EvaPose.ControlPanelA;
                case "Picking Roc Sample":
                    return EvaPose.RockSample;
                case "Playing Golf":
                    return EvaPose.Golf;
                case "Smashing Banana":
                    return EvaPose.Banana;
                case "Spinning Wingnut":
                    return EvaPose.Wingnut;
                case "Idle (Floating)":
                case "Low G Bound (floating)":
                case "Ragdoll":
                case "Grappled":
                case "Semi Deployed Parachute":
                    return EvaPose.Float;
                default: // construction mode, or a state that a mod adds
                    return motion.OnSurface ? EvaPose.Idle : motion.Splashed ? EvaPose.SwimIdle : EvaPose.Float;
            }
        }

        /// <summary>
        /// Percent of a side step in a diagonal walk.
        /// </summary>
        public static sbyte SideStep(string state, in EvaMotion motion) =>
            FollowsKeys(state) && Math.Abs(motion.Forward) > Threshold
                ? (sbyte)Math.Round(100 * Math.Max(-1, Math.Min(1, motion.Right)))
                : (sbyte)0;

        /// <summary>The poses that <see cref="EvaLook.SideStep"/> can be mixed into.</summary>
        public static bool HasSideStep(EvaPose pose) =>
            pose == EvaPose.WalkForward || pose == EvaPose.WalkBack || pose == EvaPose.Run || pose == EvaPose.LowGravityWalk;

        private static EvaPose Direction(in EvaMotion motion, EvaPose forward)
        {
            if (motion.Forward > Threshold) return forward;
            if (motion.Forward < -Threshold) return EvaPose.WalkBack;
            if (motion.Right > Threshold) return EvaPose.StrafeRight;
            if (motion.Right < -Threshold) return EvaPose.StrafeLeft;
            return forward;
        }
    }

    /// <summary>
    /// Follows one of our own kerbals: keeps the pose KSP picked when the kerbal entered its state, and says when to send.
    /// </summary>
    public sealed class EvaPoseTracker
    {
        /// <summary>Fast enough for a jump (0.2 s), and never more messages than positions.</summary>
        public static readonly TimeSpan ShortestInterval = TimeSpan.FromMilliseconds(50);

        /// <summary>For players who joined, or whose game loaded the kerbal, after the last change.</summary>
        public static readonly TimeSpan RepeatInterval = TimeSpan.FromSeconds(3);

        private string _state;
        private double _enteredAt;
        private EvaPose _pose;
        private bool _hasSent;
        private EvaLook _sent;
        private DateTime _sentAt;

        public EvaPose Next(string state, double enteredAt, in EvaMotion motion)
        {
            // The low gravity walk alternates between a step on the ground and a flight, but it is one animation.
            if (state == "Low G Bound (floating)" && _state != null && _state.StartsWith("Low G Bound"))
                return _pose;

            if (state != _state || enteredAt != _enteredAt || EvaPoses.FollowsKeys(state))
                _pose = EvaPoses.FromState(state, motion);
            _state = state;
            _enteredAt = enteredAt;
            return _pose;
        }

        /// <summary>
        /// Returns true when the look has to be sent now, and remembers it as sent.
        /// </summary>
        public bool ShouldSend(in EvaLook look, DateTime now)
        {
            var elapsed = now - _sentAt;
            if (_hasSent && (elapsed < ShortestInterval || look.Equals(_sent) && elapsed < RepeatInterval)) return false;

            _hasSent = true;
            _sent = look;
            _sentAt = now;
            return true;
        }
    }
}
