using LmpCommon.Eva;
using System;
using UnityEngine;

namespace LmpClient.Systems.VesselEvaSys
{
    /// <summary>
    /// Reads how a kerbal looks that KSP moves on this computer.
    /// </summary>
    internal static class OwnKerbal
    {
        private const float PushThreshold = 0.02f;

        internal static EvaLook LookOf(KerbalEVA kerbal, EvaPoseTracker tracker)
        {
            var state = kerbal.fsm.CurrentState;
            var body = kerbal.transform;
            var wanted = KerbalInternals.WantedDirection(kerbal);
            var motion = new EvaMotion
            {
                Forward = Vector3.Dot(wanted, body.forward),
                Right = Vector3.Dot(wanted, body.right),
                Turn = KerbalInternals.HeadingError(kerbal),
                HorizontalSpeed = kerbal.vessel.horizontalSrfSpeed,
                OnSurface = KerbalInternals.StandsOnSomething(kerbal),
                Splashed = kerbal.vessel.Splashed,
                FaceUp = Vector3.Dot(body.forward, kerbal.fUp) > 0,
                Variant = state == kerbal.st_idle_b_gr ? KerbalInternals.RandomIdle(kerbal) : kerbal.Animations.controlPanelAnimSelector
            };

            var pose = tracker.Next(state.name, state.TimeAtStateEnter, motion);
            return new EvaLook
            {
                Pose = pose,
                SideStep = EvaPoses.SideStep(state.name, motion),
                Speed = pose == EvaPose.LowGravityWalk || state == kerbal.st_bound_gr_fps ? LowGravitySpeed(kerbal) : EvaLook.NormalSpeed,
                Gear = GearOf(kerbal),
                Thrust = kerbal.JetpackDeployed ? ThrustOf(Quaternion.Inverse(body.rotation) * KerbalInternals.JetpackPush(kerbal)) : EvaThrust.None
            };
        }

        /// <summary>
        /// KSP stretches one step of the walk over the time the kerbal is in the air. Rounded, because every step differs a bit.
        /// </summary>
        private static byte LowGravitySpeed(KerbalEVA kerbal)
        {
            var speed = kerbal.Animations.walkLowGee.State.length * 0.5f / (kerbal.lastBoundStep + kerbal.boundFrequency);
            return (byte)(Math.Round(Mathf.Clamp01(speed) * 20) * 5);
        }

        private static EvaGear GearOf(KerbalEVA kerbal)
        {
            var gear = EvaGear.None;
            if (kerbal.JetpackDeployed) gear |= EvaGear.Jetpack;
            if (kerbal.lampOn) gear |= EvaGear.Lamp;
            if (KerbalInternals.HelmetOn(kerbal)) gear |= EvaGear.Helmet;
            if (KerbalInternals.NeckRingOn(kerbal)) gear |= EvaGear.NeckRing;
            if (kerbal.VisorState == KerbalEVA.VisorStates.Lowered || kerbal.VisorState == KerbalEVA.VisorStates.Lowering) gear |= EvaGear.VisorDown;
            return gear;
        }

        private static EvaThrust ThrustOf(Vector3 push)
        {
            var thrust = EvaThrust.None;
            if (push.x > PushThreshold) thrust |= EvaThrust.Right;
            if (push.x < -PushThreshold) thrust |= EvaThrust.Left;
            if (push.y > PushThreshold) thrust |= EvaThrust.Up;
            if (push.y < -PushThreshold) thrust |= EvaThrust.Down;
            if (push.z > PushThreshold) thrust |= EvaThrust.Forward;
            if (push.z < -PushThreshold) thrust |= EvaThrust.Back;
            return thrust;
        }
    }
}
