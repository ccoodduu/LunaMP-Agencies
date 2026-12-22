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
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            _others.Clear();
            _bodies.Clear();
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
            part = null;
            posture = AboardPosture.Seated;
            position = Vector3.zero;
            rotation = Quaternion.identity;
            try
            {
                return Walker != null && Walker.TryGetFeet(out part, out posture, out position, out rotation);
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Walking inside vessels is switched off: {e}");
                Walker = null;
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

            foreach (var gone in _others.Values.Where(o => Time.realtimeSinceStartup > o.ReceivedAt + ForgetAfter).ToList())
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
            var walking = TryGetFeet(out var part, out _, out var position, out var rotation);
            var partId = walking ? part.flightID : 0;
            CameraManager.Instance.SetCameraFlight();
            if (kerbalName == null) return;

            _afterRebuild = () =>
            {
                CameraManager.Instance.SetCameraIVA(OwnBody, true);
                if (!walking) return;
                CoroutineUtil.StartConditionRoutine("StandUpAfterRebuild",
                    () => Walker.StandUpAt(CrewSeats.FindPart(CurrentVessel, partId), position, rotation),
                    () => Walker != null && CurrentVessel != null && CrewSeats.FindPart(CurrentVessel, partId)?.internalModel != null, 300);
            };
        }

        public void AfterRebuild()
        {
            var resume = _afterRebuild;
            _afterRebuild = null;
            if (resume != null) CoroutineUtil.StartConditionRoutine("SitDownAfterRebuild", resume, () => OwnBody != null && OwnBody.protoCrewMember.seat != null, 300);
        }

        #endregion
    }
}
