using LmpClient.Base;
using LmpClient.Systems.Agency;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Utilities;
using LmpClient.VesselUtilities;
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

        /// <summary>
        /// How long the vessel with our kerbal may take to arrive after it left ours
        /// </summary>
        private const float WaitForKerbal = 3f;

        /// <summary>
        /// Two games never have two vessels at exactly the same distance. Closer than this, the vessels could be inside each other
        /// when another player begins to fly one of them.
        /// </summary>
        private const float SafeGap = 20f;

        private readonly Dictionary<string, PlayerAboard> _others = new Dictionary<string, PlayerAboard>();
        private readonly Dictionary<string, KerbalBody> _bodies = new Dictionary<string, KerbalBody>();

        /// <summary>
        /// The hatches that somebody moved, by part and number: open or closed
        /// </summary>
        private readonly Dictionary<KeyValuePair<uint, int>, bool> _hatches = new Dictionary<KeyValuePair<uint, int>, bool>();
        private Guid _hatchVessel;

        /// <summary>
        /// What we as the pilot have not answered yet, by the player who asks for the controls
        /// </summary>
        private readonly Dictionary<string, PopupDialog> _questions = new Dictionary<string, PopupDialog>();

        private bool _reported;
        private float _reportedAt;
        private CrewSeat _reportedSeat;
        private AboardPosture _reportedPosture;
        private Action _afterRebuild;

        /// <summary>
        /// The vessel where we last had our kerbal, and since when it is not there
        /// </summary>
        private Guid _kerbalVessel;
        private float? _kerbalLeftAt;

        /// <summary>
        /// Null outside the cabin
        /// </summary>
        private Place? _place;

        private struct Place
        {
            public bool Walking;
            public uint Part;
            public AboardPosture Posture;
            public Vector3 Position;
            public Quaternion Rotation;
        }

        /// <summary>
        /// The kerbal that this player was at the time of a quicksave. Counts for the next vessel.
        /// </summary>
        public string KerbalToBeAgain { private get; set; }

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
            foreach (var player in _questions.Keys.ToList()) CloseQuestion(player);
            _reported = false;
            _afterRebuild = null;
            _place = null;
            _kerbalVessel = Guid.Empty;
        }

        #endregion

        #region Own kerbal

        public static bool IsFree(string kerbalName) => AvatarPolicy.IsFreeFor(kerbalName, Me, LockSystem.LockQuery.GetAvatarPlayer);

        /// <summary>
        /// Whether this player can be the kerbal: no other player is, and the vessel does not belong to another agency. The own kerbal, who
        /// came with a docked vessel, stays the own one also there. Otherwise the player would not follow it when the vessels part
        /// </summary>
        public static bool MayBe(string kerbalName) => IsFree(kerbalName) &&
            (CurrentVessel == null || kerbalName == Singleton.OwnKerbal || AgencySystem.Singleton.CanControlVessel(CurrentVessel.id));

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
            if (KerbalIsAway(vessel, own))
            {
                if (vessel == CurrentVessel && _kerbalLeftAt == null)
                    LunaScreenMsg.PostScreenMessage($"{own} is in the part that left. You follow when it is {SafeGap} m away.", 1f, ScreenMessageStyle.UPPER_CENTER);
                return;
            }

            var camera = KerbalOfCamera?.protoCrewMember.name;
            var wanted = AvatarPolicy.Choose(vessel.GetVesselCrew().Select(k => k.name).Where(MayBe), camera != null && IsFree(camera) ? camera : own ?? KerbalToBeAgain,
                Me, LockSystem.LockQuery.GetAvatarPlayer);
            KerbalToBeAgain = null;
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

        /// <summary>
        /// Our vessel became part of this one, and arrives in it in a moment. Until then our kerbal is nowhere, but we do not take another
        /// </summary>
        public void KerbalArrivesIn(Guid vesselId)
        {
            _kerbalVessel = vesselId;
            _kerbalLeftAt = null;
        }

        /// <summary>
        /// When our kerbal is in the part of the vessel that undocks, we follow it as soon as that is safe. Until then it stays our kerbal.
        /// The pilot stays where KSP leaves the pilot.
        /// </summary>
        private bool KerbalIsAway(Vessel vessel, string own)
        {
            if (own == null) return false;
            if (IsCrew(vessel, own))
            {
                _kerbalVessel = vessel.id;
                _kerbalLeftAt = null;
                return false;
            }
            if (_kerbalVessel != vessel.id || !VesselCommon.IsSpectating) return false;

            var other = FlightGlobals.VesselsLoaded.FirstOrDefault(v => v != vessel && !v.isEVA && IsCrew(v, own));
            if (other == null)
            {
                _kerbalLeftAt = _kerbalLeftAt ?? Time.realtimeSinceStartup;
                return Time.realtimeSinceStartup < _kerbalLeftAt + WaitForKerbal;
            }

            _kerbalLeftAt = null;
            if (!LockSystem.LockQuery.ControlLockExists(other.id) && Gap(vessel, other) < SafeGap) return true;

            LunaLog.Log($"[LMP]: {own} left with vessel {other.id}, following");
            if (KerbalOfCamera != null) CameraManager.Instance.SetCameraFlight();
            _afterRebuild = _place is Place place ? () => BackToCabin(place) : (Action)null;
            _kerbalVessel = other.id;
            FlightGlobals.ForceSetActiveVessel(other);
            AfterRebuild();
            return true;
        }

        private static float Gap(Vessel one, Vessel other) => Mathf.Sqrt(one.parts.Min(p =>
            other.parts.Min(o => (p.transform.position - o.transform.position).sqrMagnitude)));

        private static bool IsCrew(Vessel vessel, string kerbalName) => vessel.GetVesselCrew().Any(k => k.name == kerbalName);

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
            var away = KerbalIsAway(vessel, own);
            if (vessel != CurrentVessel) return;

            if (!away) _place = PlaceInCabin();
            var place = own == null || away ? new Place() : _place.GetValueOrDefault();
            var posture = place.Walking ? place.Posture : AboardPosture.Seated;
            var seat = CrewSeats.Of(vessel, own);
            if (place.Walking) seat = new CrewSeat(place.Part, seat.Index);

            var changed = posture != _reportedPosture || seat.Part != _reportedSeat.Part || seat.Index != _reportedSeat.Index;
            if (posture == AboardPosture.Seated && !changed && Time.realtimeSinceStartup < _reportedAt + SeatedInterval) return;

            MessageSender.SendState(vessel.id, own, seat, posture, place.Position, place.Rotation);
            _reported = true;
            _reportedAt = Time.realtimeSinceStartup;
            _reportedSeat = seat;
            _reportedPosture = posture;
        }

        private static Place? PlaceInCabin()
        {
            if (KerbalOfCamera == null) return null;

            var walking = TryGetFeet(out var part, out var posture, out var position, out var rotation);
            return new Place { Walking = walking, Part = walking ? part.flightID : 0, Posture = posture, Position = position, Rotation = rotation };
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
            if (IsPilot)
            {
                // The server only takes an answer from the pilot, so the others get theirs first.
                if (give) foreach (var other in _questions.Keys.Where(p => p != playerName).ToList()) AnswerControl(other, false);
                MessageSender.SendControlAnswer(CurrentVessel.id, playerName, give);
            }

            CloseQuestion(playerName);
        }

        private void CloseQuestion(string playerName)
        {
            if (!_questions.TryGetValue(playerName, out var question)) return;
            _questions.Remove(playerName);
            if (question) question.Dismiss();
        }

        public void ControlWasRequested(Guid vesselId, string playerName)
        {
            if (!IsPilot || CurrentVessel.id != vesselId) return;

            CloseQuestion(playerName);
            // KSP closes the dialog that is open under the same name, and the player who asked first would never get an answer.
            _questions[playerName] = PopupDialog.SpawnPopupDialog(new Vector2(0.5f, 0.7f), new Vector2(0.5f, 0.7f),
                new MultiOptionDialog("LmpControlRequest " + playerName, $"{playerName} asks for the controls.", "Co-pilot", HighLogic.UISkin,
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
            var place = PlaceInCabin();
            if (place != null) CameraManager.Instance.SetCameraFlight();
            _afterRebuild = place != null && OwnKerbal != null ? () => BackToCabin(place.Value) : (Action)null;
        }

        public void AfterRebuild()
        {
            var resume = _afterRebuild;
            _afterRebuild = null;
            if (resume != null) CoroutineUtil.StartConditionRoutine("SitDownAfterRebuild", resume,
                () => OwnBody != null && OwnBody.HeadRenderers != null && OwnBody.protoCrewMember.seat != null, 300);
        }

        private static void BackToCabin(Place place)
        {
            // KSP measures an acceleration that is not there for a moment after it built a vessel, and FreeIva turns the player to it.
            var calmFrames = 0;
            bool StandsCalm()
            {
                var part = CurrentVessel == null || CurrentVessel.packed ? null : CrewSeats.FindPart(CurrentVessel, place.Part);
                var stands = part != null && part.internalModel != null && WithWalker(w => w.StandUpAt(part, place.Position, place.Rotation)) &&
                             TryGetFeet(out _, out var posture, out _, out _) && posture == place.Posture;
                calmFrames = stands ? calmFrames + 1 : 0;
                return calmFrames > 30;
            }

            CameraManager.Instance.SetCameraIVA(Singleton.OwnBody, true);
            if (place.Walking) CoroutineUtil.StartConditionRoutine("StandUpAfterRebuild", () => { }, StandsCalm, 1000);
        }

        #endregion
    }
}
