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
        /// The answer of the pilot's game may take this long. After that this player goes without a kerbal that is promised
        /// </summary>
        private const float Patience = 5;

        private const float InvitationTime = 60;

        /// <summary>
        /// The kerbal may sit down this long after this player is aboard
        /// </summary>
        private const float WaitForSeat = 8;

        /// <summary>KSP needs some frames to set up a scene, and changing it during these breaks its camera.</summary>
        private const float SecondsToSettle = 2;

        private const string InvitationName = "LmpInvitation";
        private const string CraftQuestionName = "LmpLeaveCraft";

        private readonly Dictionary<string, Guid> _flights = new Dictionary<string, Guid>();
        private string _waitsFor;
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
        /// The vessel that this player came aboard this way
        /// </summary>
        private Guid _aboard;

        /// <summary>
        /// Who flew the vessel while this player was a passenger, and since when this player flies it
        /// </summary>
        private string _pilotBefore;
        private Guid _vesselBefore;
        private float? _fliesSince;

        private ConfigNode _craft;
        private EditorFacility _facility;

        private PopupDialog _invitation;
        private float _invitedAt;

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

        public void Join(string player)
        {
            CloseInvitation();
            if (With != null) return;
            if (!CanLeave)
            {
                Tell(Text.CannotLeave);
                return;
            }

            var craft = HighLogic.LoadedSceneIsEditor ? Homecoming.CraftInEditor() : null;
            if (craft == null) Begin(player);
            else AskToLeaveCraft(craft.GetValue("ship"), () => Begin(player));
        }

        public void Cancel()
        {
            // The pilot's game may have given away a seat meanwhile.
            if ((_asked ?? _departsTo) is string pilot) System.MessageSender.SendRide(RideKind.GetOut, _vessel, pilot);
            _asked = null;
            _waitsFor = null;
            _departsTo = null;
        }

        /// <summary>
        /// Like the button in KSP's menu
        /// </summary>
        public void Leave()
        {
            if (IsPassenger) VesselRemoveSystem.LeaveFlight();
        }

        public void WasInvited(string player, Guid vesselId, string craft)
        {
            if (With == player || HighLogic.LoadedScene < GameScenes.SPACECENTER) return;

            CloseInvitation();
            _invitedAt = Time.realtimeSinceStartup;
            var text = string.Format(vesselId == Guid.Empty ? Text.InvitedLater : Text.Invited, player, craft);
            if (HighLogic.LoadedSceneIsEditor && Homecoming.CraftInEditor() != null) text += "\n" + Text.LeaveCraftForInvitation;
            _invitation = Ask(InvitationName, text, new DialogGUIButton(Text.ComeAboard, () => Accept(player, vesselId)), new DialogGUIButton(Text.NotNow, () =>
                System.MessageSender.SendRide(RideKind.NotNow, vesselId, player)));
        }

        private void Accept(string player, Guid vesselId)
        {
            if (!CanLeave)
            {
                Tell(Text.CannotLeave);
                System.MessageSender.SendRide(RideKind.NotNow, vesselId, player);
                return;
            }

            Cancel();
            FindFlights();
            if (vesselId != Guid.Empty || _flights.TryGetValue(player, out var vessel) && vessel != Guid.Empty)
            {
                Begin(player);
                return;
            }

            WaitForLaunch(player);
            System.MessageSender.SendRide(RideKind.Coming, vesselId, player);
        }

        public void WasAnswered(string player, Guid vesselId, RideKind kind, string kerbal, RideRefusal refusal)
        {
            if (_asked != player || _vessel != vesselId) return;
            if (kind == RideKind.PilotDecides)
            {
                _answerAt = Time.realtimeSinceStartup + ControlRequest.AnswerTime + Patience;
                Tell(string.Format(Text.PilotDecides, player));
                return;
            }

            _asked = null;
            if (kind == RideKind.Welcome) Go(player, vesselId, kerbal, string.Format(Text.YouAre, player, kerbal));
            else if (refusal == RideRefusal.NobodyFlies) Tell(string.Format(Text.NotFlying, player));
            else if (refusal == RideRefusal.PilotSaysNo) Tell(string.Format(Text.NobodyNow, player));
            else Go(player, vesselId, null, string.Format(WhyNoKerbal(refusal), player));
        }

        private static string WhyNoKerbal(RideRefusal refusal)
        {
            switch (refusal)
            {
                case RideRefusal.HasLeft: return Text.WatchHasLeft;
                case RideRefusal.NoSeat: return Text.WatchNoSeat;
                case RideRefusal.NoKerbalAtHome: return Text.WatchNoKerbal;
                case RideRefusal.PaidCrew: return Text.WatchPaidCrew;
                default: return Text.YouWatch;
            }
        }

        public void Update()
        {
            FindFlights();
            if (_invitation != null && Time.realtimeSinceStartup > _invitedAt + InvitationTime) CloseInvitation();
            if (_asked != null && (!_flights.TryGetValue(_asked, out var asked) || asked != _vessel))
            {
                Tell(string.Format(Text.NotFlying, _asked));
                _asked = null;
            }
            else if (_asked != null && Time.realtimeSinceStartup > _answerAt)
            {
                var player = _asked;
                _asked = null;
                Go(player, _vessel, null, string.Format(Text.YouWatch, player));
            }
            else if (_waitsFor != null && !StatusSystem.Singleton.PlayerStatusList.ContainsKey(_waitsFor))
            {
                Tell(string.Format(Text.NotFlying, _waitsFor));
                _waitsFor = null;
            }
            else if (_waitsFor != null && _asked == null && _flights.TryGetValue(_waitsFor, out var vessel) && vessel != Guid.Empty && HasSettled && CanLeave)
            {
                Begin(_waitsFor);
            }

            if (_pilot != null && _thereSince != null) Arrive();
            NoticeThatPilotLeft();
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

        private void FindFlights()
        {
            _flights.Clear();
            foreach (var status in StatusSystem.Singleton.PlayerStatusList.Values)
            {
                var vessel = LockSystem.LockQuery.GetAllControlLocks(status.PlayerName).Select(l => l.VesselId).FirstOrDefault(CanCarry);
                if (vessel == Guid.Empty && !(IsTogetherWith(status.PlayerName) && (status.Building == KscBuilding.VehicleAssembly || status.Building == KscBuilding.SpaceplaneHangar))) continue;
                if (vessel != Guid.Empty && HighLogic.LoadedSceneIsFlight && FlightGlobals.ActiveVessel && FlightGlobals.ActiveVessel.id == vessel) continue;
                _flights[status.PlayerName] = vessel;
            }
        }

        private static bool CanCarry(Guid vesselId)
        {
            var vessel = FlightGlobals.FindVessel(vesselId);
            return vessel ? !vessel.isEVA && VisibilityClient.CanSee(vessel)
                : VesselProtoSystem.Singleton.VesselsUnableToLoad.Contains(vesselId) || Saved(vesselId) is ProtoVessel saved && saved.vesselType != VesselType.EVA;
        }

        /// <summary>
        /// The editor has no vessels at first, only the saved game
        /// </summary>
        private static ProtoVessel Saved(Guid vesselId) => HighLogic.CurrentGame?.flightState?.protoVessels?.FirstOrDefault(v => v != null && v.vesselID == vesselId);

        private static bool HasSettled => HighLogic.LoadedSceneIsGame && Time.timeSinceLevelLoad > SecondsToSettle && (!HighLogic.LoadedSceneIsFlight || FlightGlobals.ready);

        private static bool CanLeave => !HasSettled || !HighLogic.LoadedSceneIsFlight || VesselCommon.IsSpectating ||
                                        FlightGlobals.ActiveVessel && FlightGlobals.ClearToSave(false) == ClearToSaveStatus.CLEAR;

        private void WaitForLaunch(string player)
        {
            _waitsFor = player;
            Tell(string.Format(Text.WaitsForLaunch, player));
        }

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
            else if (VesselProtoSystem.Singleton.VesselsUnableToLoad.Contains(vessel))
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
                Go(player, vessel, null, string.Format(Text.YouWatch, player));
            }
        }

        private void Go(string player, Guid vesselId, string kerbal, string arrival)
        {
            if (!HasSettled)
            {
                // The player was fast, and that is no reason to say no.
                _departsTo = player;
                CoroutineUtil.StartConditionRoutine("FlyAlong", () =>
                {
                    if (_departsTo == player) Go(player, vesselId, kerbal, arrival);
                }, () => HasSettled || _departsTo == null, float.MaxValue);
                return;
            }

            _departsTo = null;
            if (!CanLeave)
            {
                Tell(Text.CannotLeave);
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
            GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            var index = HighLogic.CurrentGame.flightState.protoVessels.FindIndex(v => v.vesselID == vesselId);
            if (index < 0)
            {
                Tell(string.Format(Text.VesselMissing, player));
                if (kerbal != null) System.MessageSender.SendRide(RideKind.GetOut, vesselId, player);
                return;
            }

            LunaLog.Log($"[LMP]: Goes aboard {vesselId}, which {player} flies, as {kerbal ?? "nobody"}");
            GetOut();
            System.KerbalToBeAgain = kerbal;
            FlightDriver.StartAndFocusVessel("persistent", index);
            _pilot = player;
            _arrival = arrival;
            _promised = kerbal;
            _thereSince = null;
            _aboard = vesselId;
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

            Tell(!IsPassenger ? string.Format(Text.YouFly, _pilot) : isWho ? _arrival : Text.WatchHasLeft);
            _pilot = null;
            _pilotBefore = null;
        }

        /// <summary>
        /// Before the launch a kerbal who only came for this flight goes home again. The game of the pilot knows whether that is so.
        /// </summary>
        public void GetOut()
        {
            if (_aboard != Guid.Empty && IsPassenger && FlightGlobals.ActiveVessel.id == _aboard && System.Pilot is string pilot)
                System.MessageSender.SendRide(RideKind.GetOut, _aboard, pilot);
            _aboard = Guid.Empty;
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
            CloseInvitation();
            _flights.Clear();
            _pilot = null;
            _pilotBefore = null;
            _aboard = Guid.Empty;
            _craft = null;
        }

        private void CloseInvitation()
        {
            if (_invitation != null) _invitation.Dismiss();
            _invitation = null;
        }

        private static void AskToLeaveCraft(string craft, Callback go) => Ask(CraftQuestionName,
            string.Format(Text.LeaveCraft, string.Format(LocalizationContainer.GoBackText.UnfinishedName, craft)), new DialogGUIButton(Text.Go, go), new DialogGUIButton(Text.Stay, () => { }));

        private static PopupDialog Ask(string name, string text, params DialogGUIBase[] answers) => PopupDialog.SpawnPopupDialog(new Vector2(0.5f, 0.7f), new Vector2(0.5f, 0.7f),
            new MultiOptionDialog(name, text, Text.Title, HighLogic.UISkin, answers), true, HighLogic.UISkin, false);

        private static void Tell(string text) => LunaScreenMsg.PostScreenMessage(text, 8f, ScreenMessageStyle.UPPER_CENTER);
    }
}
