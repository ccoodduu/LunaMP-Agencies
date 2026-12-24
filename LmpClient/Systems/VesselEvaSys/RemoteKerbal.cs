using LmpCommon.Eva;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace LmpClient.Systems.VesselEvaSys
{
    /// <summary>
    /// Shows a kerbal that another player moves. While this is enabled KSP's state machine for the kerbal stands still: it reads
    /// our keyboard, and falls and lands on its own, so it would pick other animations than the player who moves the kerbal sees.
    /// </summary>
    public class RemoteKerbal : MonoBehaviour
    {
        private static readonly Dictionary<EvaPose, FieldInfo> AnimationFields = new Dictionary<EvaPose, FieldInfo>();

        private KerbalEVA _kerbal;
        private Animation _animation;
        private EvaLook? _shown;

        /// <summary>
        /// Not when it still belongs to a kerbal that is gone: a vessel far away loses its <see cref="KerbalEVA"/>, but not this, and gets a new
        /// one when it comes back.
        /// </summary>
        public static bool Shows(KerbalEVA kerbal)
        {
            var remote = kerbal.GetComponent<RemoteKerbal>();
            return remote && remote.enabled && remote._kerbal == kerbal;
        }

        /// <summary>
        /// Moves KSP's state machine for the kerbal to a state without any events, so that a parachute or a collision does not
        /// start it again. KSP saves the name with the vessel, so it has to be one that KSP can load.
        /// </summary>
        public static void TakeOver(KerbalEVA kerbal)
        {
            var remote = kerbal.GetComponent<RemoteKerbal>();
            if (!remote) remote = kerbal.gameObject.AddComponent<RemoteKerbal>();
            remote._kerbal = kerbal;
            remote._animation = kerbal.GetComponent<Animation>();
            remote._shown = null;
            remote.enabled = true;

            KerbalInternals.LetGoOfTheGround(kerbal);
            if (kerbal.CurrentLadderPart) kerbal.CurrentLadderPart.hasKerbalOnLadder = false;

            var still = new KFSMState(kerbal.st_idle_fl.name);
            if (!kerbal.IsChuteState) kerbal.fsm.CurrentState.OnLeave(still); // KSP cuts the parachute there
            kerbal.fsm.StartFSM(still);
            kerbal.isRagdoll = false;
        }

        /// <summary>
        /// The kerbal is ours now, or nobody's. KSP goes on from where the kerbal is.
        /// </summary>
        public void HandBack()
        {
            enabled = false;
            _animation.CrossFade(_kerbal.Animations.idle, 0.2f, PlayMode.StopAll);
            _kerbal.fsm.StartFSM(StateThatFits());
        }

        private KFSMState StateThatFits()
        {
            var heldBy = _kerbal.part.parent;
            if (heldBy && heldBy.FindModuleImplementing<ModuleGrappleNode>()) return _kerbal.st_grappled;

            var chute = _kerbal.GetComponent<ModuleEvaChute>();
            if (chute && chute.deploymentState == ModuleParachute.deploymentStates.SEMIDEPLOYED) return _kerbal.st_semi_deployed_parachute;
            if (chute && chute.deploymentState == ModuleParachute.deploymentStates.DEPLOYED) return _kerbal.st_fully_deployed_parachute;

            var onLadder = _shown.HasValue && _shown.Value.Pose >= EvaPose.LadderGrabGrounded && _shown.Value.Pose <= EvaPose.LadderDescend;
            if (onLadder && KerbalInternals.LaddersInReach(_kerbal).Count > 0) return _kerbal.st_ladder_acquire;
            if (KerbalInternals.StandsOnSomething(_kerbal)) return _kerbal.st_idle_gr;
            return _kerbal.vessel.Splashed ? _kerbal.st_swim_idle : _kerbal.st_idle_fl;
        }

        public void Update()
        {
            if (!_kerbal || !_kerbal.vessel || !VesselEvaSystem.Singleton.TryGetLook(_kerbal.vessel.id, out var look)) return;

            if (!_shown.HasValue)
            {
                _kerbal.JetpackDeployed = look.Has(EvaGear.Jetpack);
                ShowGear(look);
                StartPose(look.Pose, PlayMode.StopAll);
                AdjustPose(look);
            }
            else if (!_shown.Value.Equals(look))
            {
                var before = _shown.Value;
                // KSP uses other animations while the jetpack is out, so the pose starts again.
                var newArms = before.Has(EvaGear.Jetpack) != look.Has(EvaGear.Jetpack);
                // LMP may have synchronized this field already, and then KSP would not play the animation of the arms.
                _kerbal.JetpackDeployed = before.Has(EvaGear.Jetpack);

                if (before.Pose != look.Pose) EndPose(before.Pose);
                if (before.Gear != look.Gear) ShowGear(look);
                if (before.Pose != look.Pose || newArms)
                    StartPose(look.Pose, EvaPoses.ClipOf(look.Pose).StopsOthers ? PlayMode.StopAll : PlayMode.StopSameLayer);
                AdjustPose(look);
            }

            _shown = look;

            KerbalInternals.JetpackPush(_kerbal) = _kerbal.transform.rotation * DirectionOf(look.Thrust);
            KerbalInternals.UpdateJetpackEffects(_kerbal);
            KerbalInternals.UpdateVisor(_kerbal);
            _kerbal.Animations.SyncAnimationLayers();
        }

        private void EndPose(EvaPose pose)
        {
            var clip = EvaPoses.ClipOf(pose);
            if (!clip.RunsOut) _animation.Blend(AnimationOf(pose), 0, 0.3f);
        }

        private void StartPose(EvaPose pose, PlayMode others)
        {
            var clip = EvaPoses.ClipOf(pose);
            var animation = AnimationOf(pose);
            if (clip.StartSeconds.HasValue) animation.State.time = clip.StartSeconds.Value;
            _animation.CrossFade(animation, clip.FadeSeconds, others);
        }

        private void AdjustPose(in EvaLook look)
        {
            var animations = _kerbal.Animations;
            var animation = AnimationOf(look.Pose);
            animation.State.speed = look.Pose == EvaPose.Clamber ? animation.speedAt1Gee : look.Speed / 100f;
            if (look.Pose == EvaPose.WalkForward || look.Pose == EvaPose.Run)
            {
                var gravity = (float)_kerbal.vessel.mainBody.GeeASL;
                _animation.Blend(animations.walkLowGee, Mathf.InverseLerp(1f, _kerbal.minWalkingGee, gravity));
                animations.walkLowGee.State.speed = 2.7f; // as KSP plays it
            }

            if (EvaPoses.HasSideStep(look.Pose))
            {
                _animation.Blend(animations.strafeRight, Mathf.Clamp01(look.SideStep / 100f));
                _animation.Blend(animations.strafeLeft, Mathf.Clamp01(-look.SideStep / 100f));
            }
        }

        private void ShowGear(in EvaLook look)
        {
            KerbalInternals.ToggleJetpack(_kerbal, look.Has(EvaGear.Jetpack));

            _kerbal.lampOn = look.Has(EvaGear.Lamp);
            _kerbal.headLamp.SetActive(_kerbal.lampOn);
            var suitLights = _kerbal.part.FindModuleImplementing<ModuleColorChanger>();
            if (suitLights)
                suitLights.ToggleAction(new KSPActionParam(KSPActionGroup.Light, _kerbal.lampOn ? KSPActionType.Activate : KSPActionType.Deactivate));

            // KSP's own methods refuse for a kerbal that is not the active vessel.
            var helmet = look.Has(EvaGear.Helmet);
            var neckRing = look.Has(EvaGear.NeckRing);
            KerbalInternals.HelmetOn(_kerbal) = helmet;
            KerbalInternals.NeckRingOn(_kerbal) = neckRing;
            if (_kerbal.helmetTransform) _kerbal.helmetTransform.gameObject.SetActive(helmet);
            if (_kerbal.neckRingTransform) _kerbal.neckRingTransform.gameObject.SetActive(helmet || neckRing);
            GameEvents.OnHelmetChanged.Fire(_kerbal, helmet, neckRing);

            var visorDown = _kerbal.VisorState == KerbalEVA.VisorStates.Lowered || _kerbal.VisorState == KerbalEVA.VisorStates.Lowering;
            if (visorDown != look.Has(EvaGear.VisorDown))
            {
                if (visorDown) _kerbal.RaiseVisor();
                else _kerbal.LowerVisor();
            }
        }

        private KerbalAnimationState AnimationOf(EvaPose pose)
        {
            if (!AnimationFields.TryGetValue(pose, out var field))
                AnimationFields[pose] = field = typeof(KerbalAnimationManager).GetField(EvaPoses.ClipOf(pose).Field);
            return (KerbalAnimationState)field.GetValue(_kerbal.Animations);
        }

        private static Vector3 DirectionOf(EvaThrust thrust)
        {
            float Axis(EvaThrust positive, EvaThrust negative) => ((thrust & positive) != 0 ? 1 : 0) - ((thrust & negative) != 0 ? 1 : 0);
            return new Vector3(Axis(EvaThrust.Right, EvaThrust.Left), Axis(EvaThrust.Up, EvaThrust.Down), Axis(EvaThrust.Forward, EvaThrust.Back));
        }
    }
}
