using System;
using System.Linq;
using LmpCommon.Eva;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LmpCommonTest
{
    [TestClass]
    public class EvaPosesTest
    {
        private static readonly EvaMotion Standing = new EvaMotion { OnSurface = true };
        private static readonly DateTime Start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        /// <summary>Every state of KSP 1.12.5 that a kerbal on foot, on a ladder, in water or in space can be in.</summary>
        [DataTestMethod]
        [DataRow("Idle (Grounded)", EvaPose.Idle)]
        [DataRow("Walk (Arcade)", EvaPose.WalkForward)]
        [DataRow("Run (Arcade)", EvaPose.Run)]
        [DataRow("Low G Bound (Grounded - Arcade)", EvaPose.LowGravityWalk)]
        [DataRow("Idle (Floating)", EvaPose.Float)]
        [DataRow("Ragdoll", EvaPose.Float)]
        [DataRow("Semi Deployed Parachute", EvaPose.Float)]
        [DataRow("Fully Deployed Parachute", EvaPose.Parachute)]
        [DataRow("Swim (Idle)", EvaPose.SwimIdle)]
        [DataRow("Swim (fwd)", EvaPose.SwimForward)]
        [DataRow("Ladder (Acquire)", EvaPose.LadderGrabGrounded)]
        [DataRow("Ladder (Idle)", EvaPose.LadderIdle)]
        [DataRow("Ladder (Lean)", EvaPose.LadderIdle)]
        [DataRow("Ladder (Climb)", EvaPose.LadderClimb)]
        [DataRow("Ladder (Descend)", EvaPose.LadderDescend)]
        [DataRow("Clamber (P1)", EvaPose.Clamber)]
        [DataRow("Clamber (P3)", EvaPose.Clamber)]
        [DataRow("Planting Flag", EvaPose.PlantFlag)]
        [DataRow("Entering construction mode", EvaPose.Idle)]
        [DataRow("Welding part", EvaPose.Weld)]
        public void StateOnTheGroundGivesPose(string state, EvaPose expected) =>
            Assert.AreEqual(expected, EvaPoses.FromState(state, Standing));

        /// <summary>One state of KSP shows different animations. Which one depends on what the kerbal does.</summary>
        [TestMethod]
        public void MotionPicksTheAnimationOfAState()
        {
            Assert.AreEqual(EvaPose.TurnRight, EvaPoses.FromState("Turn to Heading", new EvaMotion { OnSurface = true, Turn = 90 }));
            Assert.AreEqual(EvaPose.TurnLeft, EvaPoses.FromState("Turn to Heading", new EvaMotion { OnSurface = true, Turn = -90 }));
            Assert.AreEqual(EvaPose.JumpStill, EvaPoses.FromState("Jumping", Standing));
            Assert.AreEqual(EvaPose.JumpForward, EvaPoses.FromState("Jumping", new EvaMotion { HorizontalSpeed = 0.8 }));
            Assert.AreEqual(EvaPose.LandForward, EvaPoses.FromState("Landing", new EvaMotion { HorizontalSpeed = 0.8 }));
            Assert.AreEqual(EvaPose.StandUpFaceDown, EvaPoses.FromState("Recover", Standing));
            Assert.AreEqual(EvaPose.StandUpFaceUp, EvaPoses.FromState("Recover", new EvaMotion { OnSurface = true, FaceUp = true }));
            Assert.AreEqual(EvaPose.SwimUpFaceDown, EvaPoses.FromState("Recover", new EvaMotion { Splashed = true }));
            Assert.AreEqual(EvaPose.Float, EvaPoses.FromState("Recover", new EvaMotion()));
            Assert.AreEqual(EvaPose.LadderGrabFloating, EvaPoses.FromState("Ladder (Acquire)", new EvaMotion()));
            Assert.AreEqual(EvaPose.WeldFloating, EvaPoses.FromState("Welding part", new EvaMotion()));
            Assert.AreEqual(EvaPose.Float, EvaPoses.FromState("Entering construction mode", new EvaMotion()));
            Assert.AreEqual(EvaPose.IdleC, EvaPoses.FromState("Idle_b (Grounded)", new EvaMotion { OnSurface = true, Variant = 2 }));
            Assert.AreEqual(EvaPose.Idle, EvaPoses.FromState("Idle_b (Grounded)", new EvaMotion { OnSurface = true, Variant = 7 }));
        }

        /// <summary>With the jetpack out KSP walks in the direction of the keys without turning the kerbal.</summary>
        [DataTestMethod]
        [DataRow(1f, 0f, EvaPose.WalkForward, 0)]
        [DataRow(-1f, 0f, EvaPose.WalkBack, 0)]
        [DataRow(0f, 1f, EvaPose.StrafeRight, 0)]
        [DataRow(0f, -1f, EvaPose.StrafeLeft, 0)]
        [DataRow(0.7f, 0.7f, EvaPose.WalkForward, 70)]
        [DataRow(-0.7f, -0.7f, EvaPose.WalkBack, -70)]
        public void KeysPickTheStepWithTheJetpackOut(float forward, float right, EvaPose pose, int sideStep)
        {
            var motion = new EvaMotion { OnSurface = true, Forward = forward, Right = right };
            Assert.AreEqual(pose, EvaPoses.FromState("Walk (FPS)", motion));
            Assert.AreEqual(sideStep, EvaPoses.SideStep("Walk (FPS)", motion));
            Assert.AreEqual(0, EvaPoses.SideStep("Walk (Arcade)", motion));
        }

        [TestMethod]
        public void EveryPoseHasItsOwnClip()
        {
            var fields = Enum.GetValues<EvaPose>().Select(pose => EvaPoses.ClipOf(pose).Field).ToList();
            CollectionAssert.AllItemsAreUnique(fields);
            Assert.AreEqual("idle", EvaPoses.ClipOf((EvaPose)200).Field, "a pose from a newer version");
        }

        /// <summary>
        /// KSP picks the animation when the kerbal enters a state. While turning, the heading passes zero, and the other
        /// player would see the kerbal turn back and forth.
        /// </summary>
        [TestMethod]
        public void PoseStaysUntilTheKerbalEntersAState()
        {
            var tracker = new EvaPoseTracker();
            Assert.AreEqual(EvaPose.TurnRight, tracker.Next("Turn to Heading", 10, new EvaMotion { OnSurface = true, Turn = 40 }));
            Assert.AreEqual(EvaPose.TurnRight, tracker.Next("Turn to Heading", 10, new EvaMotion { OnSurface = true, Turn = -2 }));
            Assert.AreEqual(EvaPose.TurnLeft, tracker.Next("Turn to Heading", 11, new EvaMotion { OnSurface = true, Turn = -90 }));
            Assert.AreEqual(EvaPose.WalkForward, tracker.Next("Walk (FPS)", 12, new EvaMotion { OnSurface = true, Forward = 1 }));
            Assert.AreEqual(EvaPose.StrafeLeft, tracker.Next("Walk (FPS)", 12, new EvaMotion { OnSurface = true, Right = -1 }));
        }

        [TestMethod]
        public void LowGravityWalkIsOneAnimation()
        {
            var tracker = new EvaPoseTracker();
            Assert.AreEqual(EvaPose.LowGravityWalk, tracker.Next("Low G Bound (Grounded - Arcade)", 1, Standing));
            Assert.AreEqual(EvaPose.LowGravityWalk, tracker.Next("Low G Bound (floating)", 2, new EvaMotion()));
            Assert.AreEqual(EvaPose.LowGravityWalk, tracker.Next("Low G Bound (Grounded - Arcade)", 3, Standing));
            Assert.AreEqual(EvaPose.Float, tracker.Next("Idle (Floating)", 4, new EvaMotion()));
        }

        /// <summary>
        /// A change goes out at once, but not more often than a position; what was held back goes out right after. The first repeats
        /// are for a message that got lost, the slow ones for players who join later.
        /// </summary>
        [TestMethod]
        public void SendsChangesAndRepeatsThem()
        {
            bool Sends(EvaPoseTracker by, EvaLook look, double after) => by.ShouldSend(look, Start.AddSeconds(after), 1000 + after);

            var tracker = new EvaPoseTracker();
            var idle = new EvaLook { Pose = EvaPose.Idle, Speed = EvaLook.NormalSpeed };
            var walk = new EvaLook { Pose = EvaPose.WalkForward, Speed = EvaLook.NormalSpeed };

            Assert.IsTrue(Sends(tracker, idle, 0));
            Assert.IsFalse(Sends(tracker, idle, 0.09));
            Assert.IsTrue(Sends(tracker, walk, 0.095));
            Assert.IsFalse(Sends(tracker, idle, 0.12), "sooner than a position");
            Assert.IsTrue(Sends(tracker, idle, 0.15));

            var sent = Enumerable.Range(0, 900).Select(i => 0.151 + i * 0.01).Where(after => Sends(tracker, idle, after)).Select(after => Math.Round(after - 0.15, 1)).ToArray();
            CollectionAssert.AreEqual(new[] { 0.1, 0.3, 1, 4, 7 }, sent, string.Join(" ", sent));
            Assert.AreEqual(1000.15, tracker.GameTime, 0.0001, "a repeat says when the pose began");
        }

        /// <summary>
        /// After a quicksave or a warp that went too far the clock goes back. A repeat with the time from before would come from the future.
        /// </summary>
        [TestMethod]
        public void ARepeatIsNeverFromTheFuture()
        {
            var tracker = new EvaPoseTracker();
            var idle = new EvaLook { Pose = EvaPose.Idle, Speed = EvaLook.NormalSpeed };
            Assert.IsTrue(tracker.ShouldSend(idle, Start, 1000));
            Assert.IsTrue(tracker.ShouldSend(idle, Start.AddSeconds(0.2), 900));
            Assert.AreEqual(900, tracker.GameTime);
        }
    }
}
