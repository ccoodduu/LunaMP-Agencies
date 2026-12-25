using LmpClient.Base;
using LmpClient.Localization;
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
        /// How long the kerbal who is to be ours may need to take a seat after we are aboard
        /// </summary>
        private const float WaitForSeat = 5f;

        /// <summary>
        /// How long the kerbal on EVA of a player who left our vessel may take to arrive
        /// </summary>
        private const float WaitForEva = 2f;

        /// <summary>
        /// How long the own kerbal may need to stand inside after it came through a hatch
        /// </summary>
        private const float LongestWayIn = 1f;

        /// <summary>
        /// How long after a docking another player may hear of it
        /// </summary>
        private const float LateNews = 10f;

        /// <summary>
        /// Two games never have two vessels at exactly the same distance. Closer than this, the vessels could be inside each other
        /// when another player begins to fly one of them.
        /// </summary>
        private const float SafeGap = 20f;

        private readonly Dictionary<string, PlayerAboard> _others = new Dictionary<string, PlayerAboard>();
        private readonly Dictionary<string, KerbalBody> _bodies = new Dictionary<string, KerbalBody>();

        /// <summary>
        /// The kerbals of the players who left our vessel, and since when
        /// </summary>
        private readonly Dictionary<string, float> _leaving = new Dictionary<string, float>();
        private readonly AvatarMemory _memory = new AvatarMemory();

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
        /// The vessel where we last had our kerbal, and since when it is not there
        /// </summary>
        private Guid _kerbalVessel;
        private float? _kerbalLeftAt;

        /// <summary>
        /// The own kerbal left the vessel and is not ready outside yet
        /// </summary>
        private bool _isGoingOutside;

        /// <summary>
        /// The vessel that the own kerbal climbed into, and when
        /// </summary>
        private Guid _boardedVessel;
        private float _boardedAt;

        /// <summary>
        /// What the others do not know yet while the own kerbal is on the way in
        /// </summary>
        private Action _tellOthers;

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
        /// The kerbal that this player was at the time of a quicksave, or that the pilot promised. Counts for the next vessel.
        /// </summary>
        public string KerbalToBeAgain
        {
            set
            {
                _kerbalToBe = value;
                _waitsForSeatSince = null;
                if (value != null) _watched = Guid.Empty;
            }
        }

        private string _kerbalToBe;
        private float? _waitsForSeatSince;

        /// <summary>
        /// The vessel where this player only watches, and until when. The free kerbals there can be promised to friends who still load the flight
        /// </summary>
        private Guid _watched;
        private float _watchesUntil;

        public void OnlyWatch(Guid vesselId)
        {
            _watched = vesselId;
            _watchesUntil = Time.realtimeSinceStartup + RidePolicy.KeepSeat;
        }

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
            GameEvents.onAttemptEva.Add(AttemptEva);
            GameEvents.onAttemptTransfer.Add(AttemptTransfer);
            GameEvents.onGameSceneLoadRequested.Add(SceneEnds);
            GameEvents.onLevelWasLoadedGUIReady.Add(FlyAlong.SceneBegins);
            GameEvents.onFlightReady.Add(FlyAlong.FlightReady);
            SetupRoutine(new RoutineDefinition(500, RoutineExecution.Update, TakeKerbal));
            SetupRoutine(new RoutineDefinition(100, RoutineExecution.Update, ReportPlace));
            SetupRoutine(new RoutineDefinition(0, RoutineExecution.LateUpdate, ShowOthers));
            SetupRoutine(new RoutineDefinition(500, RoutineExecution.Update, MoveHatches));
            SetupRoutine(new RoutineDefinition(100, RoutineExecution.Update, ReportProps));
            SetupRoutine(new RoutineDefinition(0, RoutineExecution.LateUpdate, ShowProps));
            SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, UpdateRequests));
            SetupRoutine(new RoutineDefinition(100, RoutineExecution.Update, SendOrders));
            SetupRoutine(new RoutineDefinition(500, RoutineExecution.Update, UpdateTarget));
            SetupRoutine(new RoutineDefinition(250, RoutineExecution.Update, UpdateRides));
            SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, ReadKeys));
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            GameEvents.onAttemptEva.Remove(AttemptEva);
            GameEvents.onAttemptTransfer.Remove(AttemptTransfer);
            GameEvents.onGameSceneLoadRequested.Remove(SceneEnds);
            GameEvents.onLevelWasLoadedGUIReady.Remove(FlyAlong.SceneBegins);
            GameEvents.onFlightReady.Remove(FlyAlong.FlightReady);
            _others.Clear();
            _bodies.Clear();
            _leaving.Clear();
            _hatches.Clear();
            _memory.Clear();
            Requests.Clear();
            Roles.Clear();
            Orders.Clear();
            Target.Clear();
            Props.Clear();
            FlyAlong.Clear();
            Boarding.Clear();
            _reported = false;
            _afterRebuild = null;
            _tellOthers = null;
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

        /// <summary>
        /// Which player left as which kerbal
        /// </summary>
        public AvatarMemory Memory => _memory;

        public void Remember(AboardMemoryMsgData memory)
        {
            for (var i = 0; i < memory.Kerbals.Length; i++) _memory.Remember(memory.Kerbals[i], memory.Players[i]);
        }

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
            if (KerbalIsAway(vessel, own)) return;
            if (own == null || !IsCrew(vessel, own))
            {
                if (KerbalIsToCome(vessel)) return;
                if (vessel.id == _watched && VesselCommon.IsSpectating && Time.realtimeSinceStartup < _watchesUntil)
                {
                    if (own != null) LockSystem.Singleton.ReleaseAvatarLock();
                    return;
                }
            }

            var camera = KerbalOfCamera?.protoCrewMember.name;
            var wanted = AvatarPolicy.Choose(vessel.GetVesselCrew().Select(k => k.name).Where(MayBe), camera != null && IsFree(camera) ? camera : own ?? _kerbalToBe,
                Me, LockSystem.LockQuery.GetAvatarPlayer, _memory);
            KerbalToBeAgain = null;
            if (wanted == null)
            {
                if (own != null) LockSystem.Singleton.ReleaseAvatarLock();
            }
            else if (wanted != own)
            {
                // Only who leaves as a kerbal comes back as it. Trying another one aboard is not leaving.
                if (own != null && !IsCrew(vessel, own)) LockSystem.Singleton.ReleaseAvatarLock();
                LockSystem.Singleton.AcquireAvatarLock(wanted);
            }
            else if (camera != null && camera != own && OwnBody != null)
            {
                CameraManager.Instance.SetCameraIVA(OwnBody, true);
            }
        }

        /// <summary>
        /// Another kerbal could be free, but ours is about to take a seat
        /// </summary>
        private bool KerbalIsToCome(Vessel vessel)
        {
            if (_kerbalToBe == null || IsCrew(vessel, _kerbalToBe)) return false;

            _waitsForSeatSince = _waitsForSeatSince ?? Time.realtimeSinceStartup;
            return Time.realtimeSinceStartup < _waitsForSeatSince + WaitForSeat;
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
            _isGoingOutside = false;
            if (own == null) return false;
            if (IsCrew(vessel, own))
            {
                _kerbalVessel = vessel.id;
                _kerbalLeftAt = null;
                return false;
            }
            if (_kerbalVessel != vessel.id) return false;

            var other = FlightGlobals.VesselsLoaded.FirstOrDefault(v => v != vessel && IsCrew(v, own));
            // KSP goes there itself as soon as the kerbal is ready, also with the pilot.
            _isGoingOutside = other != null && other.isEVA;
            if (_isGoingOutside) return true;
            if (!VesselCommon.IsSpectating) return false;

            if (other == null)
            {
                _kerbalLeftAt = _kerbalLeftAt ?? Time.realtimeSinceStartup;
                return Time.realtimeSinceStartup < _kerbalLeftAt + WaitForKerbal;
            }

            _kerbalLeftAt = null;
            if (!LockSystem.LockQuery.ControlLockExists(other.id) && Gap(vessel, other) < SafeGap)
            {
                LunaScreenMsg.PostScreenMessage(string.Format(LocalizationContainer.AboardText.PartLeft, own, SafeGap), 1f, ScreenMessageStyle.UPPER_CENTER);
                return true;
            }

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

        /// <summary>
        /// The pilot may send anybody who is not another player, a passenger only the own kerbal.
        /// </summary>
        /// <param name="onlyPilot">What a passenger reads</param>
        private bool MaySend(ProtoCrewMember kerbal, string onlyPilot)
        {
            if (VesselCommon.IsSpectating ? kerbal.name == OwnKerbal : IsFree(kerbal.name)) return true;

            LunaScreenMsg.PostScreenMessage(string.Format(IsFree(kerbal.name) ? onlyPilot : LocalizationContainer.AboardText.OtherPlayer, kerbal.name),
                3f, ScreenMessageStyle.UPPER_CENTER);
            return false;
        }

        /// <summary>
        /// KSP and FreeIva both ask here before a kerbal goes outside.
        /// </summary>
        private void AttemptEva(ProtoCrewMember kerbal, Part part, Transform airlock)
        {
            if (MaySend(kerbal, LocalizationContainer.AboardText.PilotSendsOutside)) LetGoOfProp();
            else FlightEVA.fetch.overrideEVA = true;
        }

        /// <summary>
        /// KSP asks here before the player chooses the other part. The game of a player puts its own kerbal back, so moving it does nothing.
        /// </summary>
        private void AttemptTransfer(ProtoCrewMember kerbal, Part part, CrewHatchController hatch)
        {
            if (!MaySend(kerbal, LocalizationContainer.AboardText.PilotSendsToPart)) hatch.overrideTransfer = true;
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
            var away = KerbalIsAway(vessel, own);
            if (vessel != CurrentVessel) return;
            // Outside, the others do not have the kerbal yet, so its body stays where it is. Inside, it does not stand at its place yet.
            if (_isGoingOutside || IsComingIn) return;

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

        /// <summary>
        /// Tells the others that our kerbal came in, once it stands behind the hatch or when the flight ends. They hear first where that is.
        /// </summary>
        public void WhenInside(Guid vesselId, Action tellOthers)
        {
            _boardedVessel = vesselId;
            _boardedAt = Time.realtimeSinceStartup;
            TellWhoCameIn();
            _tellOthers = tellOthers;
            var latest = Time.realtimeSinceStartup + LongestWayIn;
            CoroutineUtil.StartConditionRoutine("WhenInside", TellWhoCameIn,
                () => Walker == null || !IsComingIn && CurrentVessel != null || Time.realtimeSinceStartup > latest, float.MaxValue);
        }

        private void TellWhoCameIn()
        {
            if (_tellOthers == null) return;

            ReportPlace();
            var tellOthers = _tellOthers;
            _tellOthers = null;
            tellOthers();
        }

        private void SceneEnds(GameScenes next)
        {
            TellWhoCameIn();
            FlyAlong.SceneEnds(next);
        }

        /// <summary>
        /// The own kerbal climbed into one of these vessels so short ago that not every game knew it when they docked
        /// </summary>
        public bool HasJustBoarded(params Guid[] vessels) => vessels.Contains(_boardedVessel) && Time.realtimeSinceStartup < _boardedAt + LateNews;

        private static bool IsComingIn
        {
            get
            {
                var isComingIn = false;
                WithWalker(w => isComingIn = w.IsComingIn);
                return isComingIn;
            }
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
                if (_others.TryGetValue(state.PlayerName, out var left)) _leaving[left.KerbalName] = Time.realtimeSinceStartup;
                _others.Remove(state.PlayerName);
                return;
            }

            // Who comes aboard does not know which hatches are open.
            if (IsPilot && !_others.ContainsKey(state.PlayerName) && _hatchVessel == vessel.id)
                foreach (var hatch in _hatches)
                    MessageSender.SendHatch(vessel.id, hatch.Key.Key, hatch.Key.Value, hatch.Value);
            if (!_others.ContainsKey(state.PlayerName)) Props.SendAll();

            _others.TryGetValue(state.PlayerName, out var earlier);
            _others[state.PlayerName] = new PlayerAboard(state, earlier);
            _leaving.Remove(state.KerbalName);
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
                _leaving.Clear();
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
                if (_bodies[name].Exists)
                {
                    if (_leaving.TryGetValue(name, out var since) && Time.realtimeSinceStartup < since + WaitForEva) continue;
                    _bodies[name].BackToSeat();
                }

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

        #region Props

        public AboardProps Props { get; } = new AboardProps();
        private bool _propsFailed;

        private void ReportProps()
        {
            if (CurrentVessel != null && !_propsFailed) _propsFailed = !WithWalker(w => Props.Report(CurrentVessel, w));
        }

        private void LetGoOfProp()
        {
            if (CurrentVessel != null && !_propsFailed) WithWalker(w => Props.LetGo(CurrentVessel, w));
        }

        private void ShowProps()
        {
            if (CurrentVessel != null && !_propsFailed) _propsFailed = !WithWalker(w => Props.Show(CurrentVessel, w));
        }

        #endregion

        #region Friends who come aboard

        public FlyAlong FlyAlong { get; } = new FlyAlong();
        public Boarding Boarding { get; } = new Boarding();

        private void UpdateRides()
        {
            FlyAlong.Update();
            Boarding.Update();
        }

        private void ReadKeys()
        {
            FlyAlong.ReadKeys();
            Boarding.ReadKeys();
        }

        #endregion

        #region Controls

        public bool IsPilot => CurrentVessel != null && LockSystem.LockQuery.ControlLockBelongsToPlayer(CurrentVessel.id, Me);

        /// <summary>
        /// The player who flies the vessel we are aboard, or null
        /// </summary>
        public string Pilot => CurrentVessel == null ? null : LockSystem.LockQuery.GetControlLockOwner(CurrentVessel.id);

        public ControlRequests Requests { get; } = new ControlRequests();

        /// <summary>
        /// Who is the engineer and the navigator, what the engineer orders, and the target of the pilot and the navigator
        /// </summary>
        public RoleControls Roles { get; } = new RoleControls();
        public Orders Orders { get; } = new Orders();
        public SharedTarget Target { get; } = new SharedTarget();

        private void UpdateRequests()
        {
            Requests.Update();
            Roles.Update();
        }

        private void SendOrders() => Orders.SendCollected();

        private void UpdateTarget() => Target.Update();

        #endregion

        #region Rebuild of the vessel

        /// <summary>
        /// The bodies and the interior of the vessel we are aboard are about to be destroyed. The camera must not be in them.
        /// </summary>
        public void BeforeRebuild()
        {
            LetGoOfProp();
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
