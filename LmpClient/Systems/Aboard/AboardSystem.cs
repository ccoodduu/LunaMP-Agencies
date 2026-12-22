using LmpClient.Base;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Utilities;
using LmpCommon.Aboard;
using LmpCommon.Message.Data.Aboard;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.Aboard
{
    /// <summary>
    /// Several players aboard one vessel: gives this player a kerbal of its own, tells the others aboard where it is, and shows theirs.
    /// See docs/design/shared-vessel.md
    /// </summary>
    public class AboardSystem : MessageSystem<AboardSystem, AboardMessageSender, AboardMessageHandler>
    {
        #region Fields & properties

        private const float SeatedInterval = 1f;

        /// <summary>
        /// A player who is gone without telling, for example because the game crashed
        /// </summary>
        private const float ForgetAfter = 10f;

        private readonly Dictionary<string, PlayerAboard> _others = new Dictionary<string, PlayerAboard>();
        private readonly Dictionary<string, KerbalBody> _bodies = new Dictionary<string, KerbalBody>();

        /// <summary>
        /// The hatches that somebody moved, by part and number: open or closed
        /// </summary>
        private readonly Dictionary<KeyValuePair<uint, int>, bool> _hatches = new Dictionary<KeyValuePair<uint, int>, bool>();
        private Guid _hatchVessel;

        private bool _reported;
        private float _reportedAt;
        private CrewSeat _reportedSeat;
        private AboardPosture _reportedPosture;
        private Action _afterRebuild;

        /// <summary>
        /// Null when the player cannot leave the seat
        /// </summary>
        public static IWalker Walker { get; set; }

        /// <summary>
        /// The other players aboard our vessel, by player name
        /// </summary>
        public IReadOnlyDictionary<string, PlayerAboard> Others => _others;

        /// <summary>
        /// The name of the kerbal that this player is, or null
        /// </summary>
        public string OwnKerbal => LockSystem.LockQuery.GetAvatarKerbal(Me);

        private static string Me => SettingsSystem.CurrentSettings.PlayerName;

        private static Vessel CurrentVessel => HighLogic.LoadedSceneIsFlight && FlightGlobals.ready && FlightGlobals.ActiveVessel != null &&
                                               FlightGlobals.ActiveVessel.loaded ? FlightGlobals.ActiveVessel : null;

        private static Kerbal KerbalOfCamera => CameraManager.Instance != null && CameraManager.Instance.currentCameraMode == CameraManager.CameraMode.IVA
            ? CameraManager.Instance.IVACameraActiveKerbal : null;

        #endregion

        #region Base overrides

        public override string SystemName { get; } = nameof(AboardSystem);

        protected override void OnEnabled()
        {
            base.OnEnabled();
            SetupRoutine(new RoutineDefinition(500, RoutineExecution.Update, TakeKerbal));
            SetupRoutine(new RoutineDefinition(100, RoutineExecution.Update, ReportPlace));
            SetupRoutine(new RoutineDefinition(0, RoutineExecution.LateUpdate, ShowOthers));
            SetupRoutine(new RoutineDefinition(500, RoutineExecution.Update, MoveHatches));
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            _others.Clear();
            _bodies.Clear();
            _hatches.Clear();
            _reported = false;
            _afterRebuild = null;
        }

        #endregion

        #region Own kerbal

        public static bool IsFree(string kerbalName) => AvatarPolicy.IsFreeFor(kerbalName, Me, LockSystem.LockQuery.GetAvatarPlayer);

        /// <summary>
        /// The body of the kerbal that this player is, or null
        /// </summary>
        public Kerbal OwnBody => OwnKerbal is string name && CurrentVessel != null
            ? CurrentVessel.GetVesselCrew().FirstOrDefault(k => k.name == name)?.KerbalRef : null;

        /// <summary>
        /// The kerbal whose eyes the camera key goes to next, or null when there is no other
        /// </summary>
        public Kerbal NextBody()
        {
            var crew = CurrentVessel.GetVesselCrew().Where(k => k.KerbalRef != null).ToList();
            var next = AvatarPolicy.Next(crew.Select(k => k.name), OwnKerbal, Me, LockSystem.LockQuery.GetAvatarPlayer);
            return next == OwnKerbal ? null : crew.FirstOrDefault(k => k.name == next)?.KerbalRef;
        }

        public bool AnyOtherPlayerIsCrew => CurrentVessel != null && CurrentVessel.GetVesselCrew().Any(k => !IsFree(k.name));

        private void TakeKerbal()
        {
            var own = OwnKerbal;
            if (!HighLogic.LoadedSceneIsFlight && own != null)
            {
                LockSystem.Singleton.ReleaseAvatarLock();
                return;
            }

            var vessel = CurrentVessel;
            if (vessel == null) return;

            var camera = KerbalOfCamera?.protoCrewMember.name;
            var wanted = AvatarPolicy.Choose(vessel.GetVesselCrew().Select(k => k.name), camera != null && IsFree(camera) ? camera : own,
                Me, LockSystem.LockQuery.GetAvatarPlayer);
            if (wanted == null)
            {
                if (own != null) LockSystem.Singleton.ReleaseAvatarLock();
            }
            else if (wanted != own)
            {
                LockSystem.Singleton.AcquireAvatarLock(wanted);
            }
            else if (camera != null && camera != own && OwnBody != null)
            {
                CameraManager.Instance.SetCameraIVA(OwnBody, true);
            }
        }

        private void ReportPlace()
        {
            var vessel = CurrentVessel;
            if (vessel == null)
            {
                if (_reported && !HighLogic.LoadedSceneIsFlight)
                {
                    MessageSender.SendLeft();
                    _reported = false;
                }
                return;
            }

            var own = OwnKerbal;
            var seat = CrewSeats.Of(vessel, own);
            var posture = AboardPosture.Seated;
            var position = Vector3.zero;
            var rotation = Quaternion.identity;
            if (own != null && TryGetFeet(out var part, out var newPosture, out position, out rotation))
            {
                posture = newPosture;
                seat = new CrewSeat(part.flightID, seat.Index);
            }

            var changed = posture != _reportedPosture || seat.Part != _reportedSeat.Part || seat.Index != _reportedSeat.Index;
            if (posture == AboardPosture.Seated && !changed && Time.realtimeSinceStartup < _reportedAt + SeatedInterval) return;

            MessageSender.SendState(vessel.id, own, seat, posture, position, rotation);
            _reported = true;
            _reportedAt = Time.realtimeSinceStartup;
            _reportedSeat = seat;
            _reportedPosture = posture;
        }

        public static bool TryGetFeet(out Part part, out AboardPosture posture, out Vector3 position, out Quaternion rotation)
        {
            Part itsPart = null;
            var itsPosture = AboardPosture.Seated;
            var itsPosition = Vector3.zero;
            var itsRotation = Quaternion.identity;
            var walking = false;
            if (!WithWalker(w => walking = w.TryGetFeet(out itsPart, out itsPosture, out itsPosition, out itsRotation)))
            {
                LunaLog.LogError("[LMP]: The others will not see you walk inside vessels.");
                Walker = null;
            }

            part = itsPart;
            posture = itsPosture;
            position = itsPosition;
            rotation = itsRotation;
            return walking;
        }

        /// <summary>
        /// An error in a system ends the connection, but a new version of another mod is no reason for that.
        /// </summary>
        private static bool WithWalker(Action<IWalker> action)
        {
            if (Walker == null) return true;
            try
            {
                action(Walker);
                return true;
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Error in the mod for walking inside vessels: {e}");
                return false;
            }
        }

        #endregion

        #region Others

        public void PlayerMoved(AboardStateMsgData state)
        {
            var vessel = CurrentVessel;
            if (vessel == null || state.VesselId != vessel.id)
            {
                _others.Remove(state.PlayerName);
                return;
            }

            // Who comes aboard does not know which hatches are open.
            if (IsPilot && !_others.ContainsKey(state.PlayerName) && _hatchVessel == vessel.id)
                foreach (var hatch in _hatches)
                    MessageSender.SendHatch(vessel.id, hatch.Key.Key, hatch.Key.Value, hatch.Value);

            _others[state.PlayerName] = new PlayerAboard(state);
            var kerbal = vessel.GetVesselCrew().FirstOrDefault(k => k.name == state.KerbalName);
            if (kerbal != null && state.KerbalName != OwnKerbal && state.Posture == AboardPosture.Seated)
                CrewSeats.Seat(vessel, kerbal, new CrewSeat(state.PartFlightId, state.SeatIndex));
        }

        private void ShowOthers()
        {
            if (_others.Count == 0 && _bodies.Count == 0) return;

            var vessel = CurrentVessel;
            if (vessel == null)
            {
                _others.Clear();
                _bodies.Clear();
                return;
            }

            foreach (var gone in _others.Values.Where(o => o.VesselId != vessel.id || Time.realtimeSinceStartup > o.ReceivedAt + ForgetAfter).ToList())
                _others.Remove(gone.PlayerName);

            var crew = vessel.GetVesselCrew();
            foreach (var other in _others.Values.Where(o => o.Posture != AboardPosture.Seated && o.KerbalName != OwnKerbal))
            {
                var kerbal = crew.FirstOrDefault(k => k.name == other.KerbalName);
                if (kerbal != null) ShowWalking(vessel, kerbal, other);
            }

            foreach (var name in _bodies.Keys.Where(k => !_others.Values.Any(o => o.KerbalName == k && o.Posture != AboardPosture.Seated)).ToList())
            {
                if (_bodies[name].Exists) _bodies[name].BackToSeat();
                _bodies.Remove(name);
            }
        }

        private void ShowWalking(Vessel vessel, ProtoCrewMember kerbal, PlayerAboard other)
        {
            var part = CrewSeats.FindPart(vessel, other.PartFlightId);
            if (part == null || part.internalModel == null || kerbal.KerbalRef == null) return;

            if (!_bodies.TryGetValue(kerbal.name, out var body) || !body.Exists)
                _bodies[kerbal.name] = body = new KerbalBody(kerbal.KerbalRef);
            body.Show(part, other);
        }

        #endregion

        #region Hatches

        /// <summary>
        /// This player opened or closed a hatch
        /// </summary>
        public void HatchMoved(Part part, int index, bool open)
        {
            if (!Enabled || CurrentVessel == null || part.vessel != CurrentVessel) return;

            RememberHatch(CurrentVessel.id, part.flightID, index, open);
            MessageSender.SendHatch(CurrentVessel.id, part.flightID, index, open);
        }

        public void HatchWasMoved(AboardHatchMsgData hatch) => RememberHatch(hatch.VesselId, hatch.PartFlightId, hatch.Index, hatch.Open);

        private void RememberHatch(Guid vesselId, uint partFlightId, int index, bool open)
        {
            if (_hatchVessel != vesselId) _hatches.Clear();
            _hatchVessel = vesselId;
            _hatches[new KeyValuePair<uint, int>(partFlightId, index)] = open;
        }

        /// <summary>
        /// Not only when a message comes: the interiors are created when the player first looks inside, and after a rebuild.
        /// </summary>
        private void MoveHatches()
        {
            if (_hatches.Count == 0 || Walker == null || CurrentVessel == null || CurrentVessel.id != _hatchVessel) return;

            foreach (var hatch in _hatches.ToList())
            {
                var part = CrewSeats.FindPart(CurrentVessel, hatch.Key.Key);
                if (part != null && part.internalModel != null && !WithWalker(w => w.MoveHatch(part, hatch.Key.Value, hatch.Value)))
                    _hatches.Remove(hatch.Key);
            }
        }

        #endregion

        #region Controls

        public bool IsPilot => CurrentVessel != null && LockSystem.LockQuery.ControlLockBelongsToPlayer(CurrentVessel.id, Me);

        /// <summary>
        /// The player who flies the vessel we are aboard, or null
        /// </summary>
        public string Pilot => CurrentVessel == null ? null : LockSystem.LockQuery.GetControlLockOwner(CurrentVessel.id);

        public void AskForControl()
        {
            if (CurrentVessel != null && !IsPilot) MessageSender.SendControlRequest(CurrentVessel.id);
        }

        public void AnswerControl(string playerName, bool give)
        {
            if (IsPilot) MessageSender.SendControlAnswer(CurrentVessel.id, playerName, give);
        }

        public void ControlWasRequested(Guid vesselId, string playerName)
        {
            if (!IsPilot || CurrentVessel.id != vesselId) return;

            PopupDialog.SpawnPopupDialog(new Vector2(0.5f, 0.7f), new Vector2(0.5f, 0.7f),
                new MultiOptionDialog("LmpControlRequest", $"{playerName} asks for the controls.", "Co-pilot", HighLogic.UISkin,
                    new DialogGUIButton("Give", () => AnswerControl(playerName, true)),
                    new DialogGUIButton("Keep", () => AnswerControl(playerName, false))),
                true, HighLogic.UISkin, false);
        }

        #endregion

        #region Rebuild of the vessel

        /// <summary>
        /// The bodies and the interior of the vessel we are aboard are about to be destroyed. The camera must not be in them.
        /// </summary>
        public void BeforeRebuild()
        {
            _bodies.Clear();
            _afterRebuild = null;
            if (KerbalOfCamera == null) return;

            var kerbalName = OwnKerbal;
            var walking = TryGetFeet(out var part, out var posture, out var position, out var rotation);
            var partId = walking ? part.flightID : 0;
            CameraManager.Instance.SetCameraFlight();
            if (kerbalName == null) return;

            // KSP measures an acceleration that is not there for a moment after it built a vessel, and FreeIva turns the player to it.
            var calmFrames = 0;
            bool StandsCalm()
            {
                var newPart = CurrentVessel == null || CurrentVessel.packed ? null : CrewSeats.FindPart(CurrentVessel, partId);
                var stands = newPart != null && newPart.internalModel != null && WithWalker(w => w.StandUpAt(newPart, position, rotation)) &&
                             TryGetFeet(out _, out var newPosture, out _, out _) && newPosture == posture;
                calmFrames = stands ? calmFrames + 1 : 0;
                return calmFrames > 30;
            }

            _afterRebuild = () =>
            {
                CameraManager.Instance.SetCameraIVA(OwnBody, true);
                if (walking) CoroutineUtil.StartConditionRoutine("StandUpAfterRebuild", () => { }, StandsCalm, 1000);
            };
        }

        public void AfterRebuild()
        {
            var resume = _afterRebuild;
            _afterRebuild = null;
            if (resume != null) CoroutineUtil.StartConditionRoutine("SitDownAfterRebuild", resume,
                () => OwnBody != null && OwnBody.HeadRenderers != null && OwnBody.protoCrewMember.seat != null, 300);
        }

        #endregion
    }
}
