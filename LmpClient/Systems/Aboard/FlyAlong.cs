using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.Agency;
using LmpClient.Systems.KscWalk;
using LmpClient.Systems.Lock;
using LmpClient.Systems.Quicksave;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.Status;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.Systems.VesselRemoveSys;
using LmpClient.Utilities;
using LmpClient.VesselUtilities;
using LmpCommon.Aboard;
using LmpCommon.Ksc;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.Aboard
{
    /// <summary>
    /// This player goes aboard the vessel of a friend, from any scene. See docs/design/fly-along.md
    /// </summary>
    public class FlyAlong : SubSystem<AboardSystem>
    {
        /// <summary>
        /// The answer of the pilot's game may take this long. After that this player only watches
        /// </summary>
        private const float Patience = 8;

        private const float InvitationTime = 60;

        /// <summary>
        /// After this time a player does something else, and is asked again before the game leaves that
        /// </summary>
        private const float ForgetsAfter = 600;

        /// <summary>
        /// The kerbal may sit down this long after this player is aboard
        /// </summary>
        private const float WaitForSeat = 8;

        /// <summary>KSP needs some frames to set up a scene, and changing it during these breaks its camera.</summary>
        private const float SecondsToSettle = 2;

        private const string InvitationName = "LmpInvitation";
        private const string CraftQuestionName = "LmpLeaveCraft";
        private const string ShipIsReadyName = "LmpShipIsReady";

        private readonly Dictionary<string, Guid> _flights = new Dictionary<string, Guid>();
        private string _waitsFor;
        private float _waitsSince;
        private string _asked;
        private string _departsTo;
        private Guid _vessel;
        private float _answerAt;

        /// <summary>
        /// The pilot to whom this player is on the way, or null, what the player reads aboard, and as which kerbal
        /// </summary>
        private string _pilot;
        private string _arrival;
        private string _promised;
        private float? _thereSince;

        /// <summary>
        /// The vessel that this player came aboard this way, and the kerbal who came from the astronaut complex for it, or null
        /// </summary>
        private Guid _aboard;
        private string _cameFromHome;

        /// <summary>
        /// Who flew the vessel while this player was a passenger, and since when this player flies it
        /// </summary>
        private string _pilotBefore;
        private Guid _vesselBefore;
        private float? _fliesSince;

        private ConfigNode _craft;
        private EditorFacility _facility;

        private string _inviter;
        private Guid _invitedTo;
        private string _invitedCraft;
        private float _invitedAt;
        private PopupDialog _invitation;

        /// <summary>
        /// Whether to leave the craft in the editor, or to come aboard now
        /// </summary>
        private PopupDialog _question;

        private static FlyAlongText Text => LocalizationContainer.FlyAlongText;

        /// <summary>
        /// The players with whom this one can fly along, and their vessels. Without a vessel the player still builds.
        /// </summary>
        public IReadOnlyDictionary<string, Guid> Flights => _flights;

        /// <summary>
        /// The player whom this one asked or waits for, or null
        /// </summary>
        public string With => _asked ?? _waitsFor ?? _departsTo;

        public static bool IsTogetherWith(string player) => RidePolicy.AreTogether(AgencyPresentation.GetPlayerAgency(player) == AgencySystem.Singleton.MyAgencyId,
            AgencySystem.OwnershipEnabled, SettingsSystem.ServerSettings.AgencyKerbalsPerAgency);

        public static bool IsPassenger => HighLogic.LoadedSceneIsFlight && VesselCommon.IsSpectating;

        #region Buttons

        public void Join(string player)
        {
            if (_inviter == player) ForgetInvitation();
            if (With != null) return;
            if (_flights.TryGetValue(player, out var vessel) && vessel == Guid.Empty) WaitForLaunch(player);
            else if (!CanLeave) Tell(Text.CannotLeave);
            else if (CraftToLeave is string craft)
                AskAbout(CraftQuestionName, string.Format(Text.LeaveCraft, string.Format(LocalizationContainer.GoBackText.UnfinishedName, craft)), Text.Go, () => Begin(player), Text.Stay, () => { });
            else Begin(player);
        }

        public void Cancel()
        {
            // The pilot's game may have given away a seat meanwhile.
            if ((_asked ?? _departsTo) is string pilot) System.MessageSender.SendRide(RideKind.GetOut, _vessel, pilot);
            _asked = null;
            _departsTo = null;
            StopWaiting();
        }

        /// <summary>
        /// Like the button in KSP's menu
        /// </summary>
        public void Leave()
        {
            if (IsPassenger) VesselRemoveSystem.LeaveFlight();
        }

        #endregion

        #region Invitations

        public void WasInvited(string player, Guid vesselId, string craft)
        {
            if (With == player)
            {
                if (_waitsFor == player) System.MessageSender.SendRide(RideKind.Coming, Guid.Empty, player);
                return;
            }

            if (_inviter != null && _inviter != player) Decline();
            ForgetInvitation();
            _inviter = player;
            _invitedTo = vesselId;
            _invitedCraft = craft;
            _invitedAt = Time.realtimeSinceStartup;
        }

        /// <summary>
        /// Not in the moment of the news: the game may load a scene, which has no place for a window.
        /// </summary>
        private void ShowInvitation()
        {
            if (_inviter == null) return;
            if (Time.realtimeSinceStartup > _invitedAt + InvitationTime)
            {
                Decline();
                return;
            }

            if (_invitation || !HasSettled) return;
            var text = string.Format(_invitedTo == Guid.Empty ? Text.InvitedLater : Text.Invited, _inviter, _invitedCraft);
            if (_invitedTo != Guid.Empty && CraftToLeave != null) text += "\n" + Text.LeaveCraftForInvitation;
            _invitation = Ask(InvitationName, text, new DialogGUIButton(Text.ComeAboard, Accept), new DialogGUIButton(Text.NotNow, Decline));
        }

        private void Accept()
        {
            var player = _inviter;
            if (_invitedTo != Guid.Empty && !CanLeave)
            {
                Tell(Text.CannotLeave);
                Decline();
                return;
            }

            var isReady = _invitedTo != Guid.Empty;
            ForgetInvitation();
            Cancel();
            FindFlights();
            if (isReady) Begin(player);
            else WaitForLaunch(player);
        }

        private void Decline()
        {
            System.MessageSender.SendRide(RideKind.NotNow, _invitedTo, _inviter);
            ForgetInvitation();
        }

        private void ForgetInvitation()
        {
            _inviter = null;
            if (_invitation) _invitation.Dismiss();
            _invitation = null;
        }

        #endregion

        #region Waiting for a launch

        private void WaitForLaunch(string player)
        {
            _waitsFor = player;
            _waitsSince = Time.realtimeSinceStartup;
            Tell(string.Format(Text.WaitsForLaunch, player));
            System.MessageSender.SendRide(RideKind.Coming, Guid.Empty, player);
        }

        /// <summary>
        /// Who builds hears that this player does not come after all.
        /// </summary>
        private void StopWaiting()
        {
            if (_waitsFor != null) System.MessageSender.SendRide(RideKind.NotNow, Guid.Empty, _waitsFor);
            _waitsFor = null;
            CloseQuestion();
        }

        /// <summary>
        /// Only the ship that stands ready at the space center is the one for which the player waits. What the friend flies else is not.
        /// </summary>
        private void LookForShip()
        {
            var player = _waitsFor;
            if (!StatusSystem.Singleton.PlayerStatusList.ContainsKey(player))
            {
                Tell(string.Format(Text.BuilderLeft, player));
                _waitsFor = null;
                CloseQuestion();
                return;
            }

            _flights.TryGetValue(player, out var vessel);
            switch (RidePolicy.AfterWaiting(vessel != Guid.Empty, IsUnableToLoad(vessel) || StandsReady(vessel), HighLogic.LoadedSceneIsFlight || CraftToLeave != null ||
                                                                                              Time.realtimeSinceStartup > _waitsSince + ForgetsAfter))
            {
                case RideWait.Wait:
                    CloseQuestion();
                    break;
                case RideWait.HasLeft:
                    _waitsFor = null;
                    CloseQuestion();
                    Tell(string.Format(Text.LeftWithoutYou, player));
                    break;
                case RideWait.Go when HasSettled:
                    Begin(player);
                    break;
                case RideWait.Ask when HasSettled && !_question:
                    var text = string.Format(Text.ShipIsReady, player);
                    if (CraftToLeave != null) text += "\n" + Text.LeaveCraftForInvitation;
                    AskAbout(ShipIsReadyName, text, Text.ComeAboard, () =>
                    {
                        if (CanLeave) Begin(player);
                        else Tell(Text.CannotLeave);
                    }, Text.NotNow, StopWaiting);
                    break;
            }
        }

        private static bool StandsReady(Guid vesselId)
        {
            var vessel = FlightGlobals.FindVessel(vesselId);
            return (vessel ? vessel.situation : Saved(vesselId)?.situation) == Vessel.Situations.PRELAUNCH;
        }

        #endregion

        #region Asking the pilot

        private void Begin(string player)
        {
            _waitsFor = null;
            if (!_flights.TryGetValue(player, out var vessel))
            {
                Tell(string.Format(Text.NotFlying, player));
            }
            else if (vessel == Guid.Empty)
            {
                WaitForLaunch(player);
            }
            else if (IsUnableToLoad(vessel))
            {
                Tell(string.Format(Text.VesselMissing, player));
            }
            else if (IsTogetherWith(player))
            {
                _asked = player;
                _vessel = vessel;
                _answerAt = Time.realtimeSinceStartup + Patience;
                Tell(string.Format(Text.Asked, player));
                System.MessageSender.SendRide(RideKind.Ask, vessel, player, KscWalkSystem.KerbalOutside()?.GetVesselCrew().FirstOrDefault()?.name);
            }
            else
            {
                Go(player, vessel, null, false, Text.WatchOtherAgency);
            }
        }

        private void CheckAnswer()
        {
            var player = _asked;
            if (!_flights.TryGetValue(player, out var vessel) || vessel != _vessel)
            {
                Tell(string.Format(Text.NotFlying, player));
                _asked = null;
            }
            else if (Time.realtimeSinceStartup > _answerAt)
            {
                _asked = null;
                Go(player, vessel, null, false, string.Format(Text.WatchNoAnswer, player));
            }
        }

        public void WasAnswered(string player, Guid vesselId, RideKind kind, string kerbal, bool fromHome, RideRefusal refusal)
        {
            if (_asked != player || _vessel != vesselId)
            {
                if (_aboard == vesselId) ChangePromise(player, kind, kerbal, fromHome);
                return;
            }

            if (kind == RideKind.PilotDecides)
            {
                _answerAt = Time.realtimeSinceStartup + ControlRequest.AnswerTime + Patience;
                Tell(string.Format(Text.PilotDecides, player));
                return;
            }

            _asked = null;
            if (kind == RideKind.Welcome) Go(player, vesselId, kerbal, fromHome, string.Format(Text.YouAre, player, kerbal));
            else if (refusal == RideRefusal.NobodyFlies) Tell(string.Format(Text.NotFlying, player));
            else if (refusal == RideRefusal.PilotSaysNo) Tell(string.Format(Text.NobodyNow, player));
            else Go(player, vesselId, null, false, WhyNoKerbal(refusal));
        }

        /// <summary>
        /// The answer came when this player was on the way already, or the vessel left before the kerbal could sit down.
        /// </summary>
        private void ChangePromise(string player, RideKind kind, string kerbal, bool fromHome)
        {
            var isAboard = _pilot == null;
            if (kind == RideKind.Welcome)
            {
                System.KerbalToBeAgain = _promised = kerbal;
                _cameFromHome = fromHome ? kerbal : null;
                _arrival = string.Format(Text.YouAre, player, kerbal);
            }
            else if (kind == RideKind.Refuse && System.OwnKerbal == null)
            {
                _promised = _cameFromHome = null;
                _arrival = Text.WatchTooLate;
                System.OnlyWatch(_aboard);
            }
            else
            {
                return;
            }

            if (isAboard) Tell(_arrival);
        }

        private static string WhyNoKerbal(RideRefusal refusal)
        {
            switch (refusal)
            {
                case RideRefusal.NoSeat: return Text.WatchNoSeat;
                case RideRefusal.NoKerbalAtHome: return Text.WatchNoKerbal;
                case RideRefusal.PaidCrew: return Text.WatchPaidCrew;
                default: return Text.WatchHasLeft;
            }
        }

        #endregion

        #region The way there and back

        public void Update()
        {
            FindFlights();
            ShowInvitation();
            if (_asked != null) CheckAnswer();
            else if (_waitsFor != null) LookForShip();
            if (_pilot != null && _thereSince != null) Arrive();
            NoticeThatPilotLeft();
        }

        private void Go(string player, Guid vesselId, string kerbal, bool fromHome, string arrival)
        {
            if (!HasSettled)
            {
                // The player was fast, and that is no reason to say no.
                _departsTo = player;
                CoroutineUtil.StartConditionRoutine("FlyAlong", () =>
                {
                    if (_departsTo == player) Go(player, vesselId, kerbal, fromHome, arrival);
                }, () => HasSettled || _departsTo == null, float.MaxValue);
                return;
            }

            _departsTo = null;
            var isThere = CanCarry(vesselId);
            if (!isThere || !CanLeave)
            {
                Tell(isThere ? Text.CannotLeave : string.Format(Text.NotFlying, player));
                if (kerbal != null) System.MessageSender.SendRide(RideKind.GetOut, vesselId, player);
                return;
            }

            if (HighLogic.LoadedSceneIsEditor)
            {
                _craft = Homecoming.CraftInEditor();
                _facility = EditorDriver.editorFacility;
                Homecoming.SaveUnfinishedCraft();
            }

            KscBuildingScreens.Close(KscBuildingSystem.Singleton.Current);
            KscWalkSystem.TakeHome(kerbal);
            GetOut();
            GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            var index = HighLogic.CurrentGame.flightState.protoVessels.FindIndex(v => v.vesselID == vesselId);
            LunaLog.Log($"[LMP]: Goes aboard {vesselId}, which {player} flies, as {kerbal ?? "nobody"}");
            System.KerbalToBeAgain = kerbal;
            if (kerbal == null) System.OnlyWatch(vesselId);
            FlightDriver.StartAndFocusVessel("persistent", index);
            _pilot = player;
            _arrival = arrival;
            _promised = kerbal;
            _thereSince = null;
            _aboard = vesselId;
            _cameFromHome = fromHome ? kerbal : null;
        }

        public void FlightReady()
        {
            _thereSince = Time.realtimeSinceStartup;
            if (!FlightGlobals.ActiveVessel || FlightGlobals.ActiveVessel.id != _aboard) _pilot = null;
        }

        /// <summary>
        /// The vessel can have left before the kerbal sat down, and the pilot can be gone.
        /// </summary>
        private void Arrive()
        {
            var isWho = _promised == null || System.OwnKerbal == _promised;
            if (IsPassenger && !isWho && Time.realtimeSinceStartup < _thereSince + WaitForSeat) return;

            Tell(!IsPassenger ? string.Format(Text.YouFly, _pilot) : isWho ? _arrival :
                System.OwnKerbal is string other ? string.Format(Text.YouAre, _pilot, other) : Text.WatchTooLate);
            _pilot = null;
            _pilotBefore = null;
        }

        /// <summary>
        /// The next one aboard flies, and could miss that. Who is given the controls reads it anyway.
        /// </summary>
        private void NoticeThatPilotLeft()
        {
            var vessel = HighLogic.LoadedSceneIsFlight && FlightGlobals.ActiveVessel ? FlightGlobals.ActiveVessel.id : Guid.Empty;
            if (IsPassenger || vessel != _vesselBefore)
            {
                _pilotBefore = IsPassenger ? System.Pilot ?? _pilotBefore : null;
                _vesselBefore = vessel;
                _fliesSince = null;
            }
            else if (_pilotBefore != null && System.IsPilot)
            {
                // The news that the pilot is no longer aboard can come after the controls.
                _fliesSince = _fliesSince ?? Time.realtimeSinceStartup;
                if (Time.realtimeSinceStartup < _fliesSince + Patience && System.Others.ContainsKey(_pilotBefore)) return;

                if (!System.Others.ContainsKey(_pilotBefore)) Tell(string.Format(Text.YouFly, _pilotBefore));
                _pilotBefore = null;
            }
        }

        /// <summary>
        /// Before the launch a kerbal who only came for this flight goes home again. The game of the pilot knows whether the vessel has left.
        /// </summary>
        private void GetOut()
        {
            if (_aboard != Guid.Empty && IsPassenger && FlightGlobals.ActiveVessel.id == _aboard && System.Pilot is string pilot)
                System.MessageSender.SendRide(RideKind.GetOut, _aboard, pilot, _cameFromHome, fromHome: _cameFromHome != null);
            _aboard = Guid.Empty;
        }

        public void SceneEnds(GameScenes next)
        {
            GetOut();
            CloseQuestion();
            var launches = next == GameScenes.FLIGHT && FlightDriver.StartupBehaviour != FlightDriver.StartupBehaviours.RESUME_SAVED_FILE &&
                           FlightDriver.StartupBehaviour != FlightDriver.StartupBehaviours.RESUME_SAVED_CACHE;
            if (!launches || _waitsFor == null) return;

            Tell(string.Format(Text.LaunchesAlone, _waitsFor));
            StopWaiting();
        }

        /// <summary>
        /// KSP forgets the craft on the drawing board in a flight.
        /// </summary>
        public void SceneBegins(GameScenes scene)
        {
            if (scene != GameScenes.SPACECENTER || _craft == null) return;

            if (ShipConstruction.ShipConfig == null)
            {
                ShipConstruction.ShipConfig = _craft;
                ShipConstruction.ShipType = _facility;
            }

            _craft = null;
        }

        public void Clear()
        {
            _asked = null;
            _waitsFor = null;
            _departsTo = null;
            ForgetInvitation();
            CloseQuestion();
            _flights.Clear();
            _pilot = null;
            _pilotBefore = null;
            _aboard = Guid.Empty;
            _craft = null;
        }

        #endregion

        #region What this game knows

        private static readonly KscBuilding[] BuildsOrLaunches = { KscBuilding.VehicleAssembly, KscBuilding.SpaceplaneHangar, KscBuilding.LaunchPad, KscBuilding.Runway };

        private void FindFlights()
        {
            _flights.Clear();
            foreach (var status in StatusSystem.Singleton.PlayerStatusList.Values)
            {
                var vessel = LockSystem.LockQuery.GetAllControlLocks(status.PlayerName).Select(l => l.VesselId).FirstOrDefault(CanCarry);
                if (vessel == Guid.Empty && !(IsTogetherWith(status.PlayerName) && BuildsOrLaunches.Contains(status.Building))) continue;
                if (vessel != Guid.Empty && HighLogic.LoadedSceneIsFlight && FlightGlobals.ActiveVessel && FlightGlobals.ActiveVessel.id == vessel) continue;
                _flights[status.PlayerName] = vessel;
            }
        }

        private static bool CanCarry(Guid vesselId)
        {
            var vessel = FlightGlobals.FindVessel(vesselId);
            if (vessel) return !vessel.isEVA && VisibilityClient.CanSee(vessel);
            return VisibilityClient.CanSee(vesselId) && (IsUnableToLoad(vesselId) || Saved(vesselId) is ProtoVessel saved && saved.vesselType != VesselType.EVA);
        }

        private static bool IsUnableToLoad(Guid vesselId) => VesselProtoSystem.Singleton.VesselsUnableToLoad.Contains(vesselId);

        /// <summary>
        /// The editor has no vessels at first, only the saved game
        /// </summary>
        private static ProtoVessel Saved(Guid vesselId) => HighLogic.CurrentGame?.flightState?.protoVessels?.FirstOrDefault(v => v != null && v.vesselID == vesselId);

        private static string CraftToLeave => HighLogic.LoadedSceneIsEditor && EditorLogic.fetch && EditorLogic.fetch.ship?.parts.Count > 0 ? EditorLogic.fetch.shipNameField.text : null;

        private static bool HasSettled => HighLogic.LoadedSceneIsGame && Time.timeSinceLevelLoad > SecondsToSettle && (!HighLogic.LoadedSceneIsFlight || FlightGlobals.ready);

        /// <summary>
        /// KSP also lets a player leave a vessel that falls back to the ground, as long as it is above the air. Its crew would die.
        /// </summary>
        private static bool CanLeave
        {
            get
            {
                if (!HasSettled || !HighLogic.LoadedSceneIsFlight || VesselCommon.IsSpectating) return true;
                var vessel = FlightGlobals.ActiveVessel;
                return vessel && vessel.situation != Vessel.Situations.SUB_ORBITAL && vessel.situation != Vessel.Situations.FLYING &&
                       FlightGlobals.ClearToSave(false) == ClearToSaveStatus.CLEAR;
            }
        }

        #endregion

        private void AskAbout(string name, string text, string yes, Callback doIt, string no, Callback leaveIt)
        {
            CloseQuestion();
            _question = Ask(name, text, new DialogGUIButton(yes, doIt), new DialogGUIButton(no, leaveIt));
        }

        private void CloseQuestion()
        {
            if (_question) _question.Dismiss();
            _question = null;
        }

        private static PopupDialog Ask(string name, string text, params DialogGUIBase[] answers) => PopupDialog.SpawnPopupDialog(new Vector2(0.5f, 0.7f), new Vector2(0.5f, 0.7f),
            new MultiOptionDialog(name, text, Text.Title, HighLogic.UISkin, answers), true, HighLogic.UISkin, false);

        private static void Tell(string text) => LunaScreenMsg.PostScreenMessage(text, 8f, ScreenMessageStyle.UPPER_CENTER);
    }
}
