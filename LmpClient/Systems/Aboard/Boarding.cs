using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.Agency;
using LmpClient.Systems.KscWalk;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.Status;
using LmpCommon.Aboard;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.Aboard
{
    /// <summary>
    /// Friends come aboard the vessel that this player flies. This game has the vessel, so it says who gets which kerbal and seat.
    /// See docs/design/fly-along.md
    /// </summary>
    public class Boarding : SubSystem<AboardSystem>
    {
        /// <summary>
        /// After the vessel is ready, this game may need this long to know which kerbal its own player is
        /// </summary>
        private const float WaitForOwnKerbal = 5;

        /// <summary>
        /// How long a kerbal is kept for a player who still loads the flight
        /// </summary>
        private const float KeepSeat = 120;

        private const float BetweenInvitations = 5;

        private class Guest
        {
            public string OnFoot;
            public float AskedAt;

            public bool MayCome;
            public PopupDialog Question;

            /// <summary>
            /// Who the player is aboard. Null while that is not decided
            /// </summary>
            public string Kerbal;

            /// <summary>
            /// Whether the kerbal came aboard, or still comes, for this player
            /// </summary>
            public bool TakesSeat;
            public bool Sits;
            public float PromisedAt;
        }

        private readonly Dictionary<string, Guest> _guests = new Dictionary<string, Guest>();
        private Guid _vessel;
        private float _invitedAt = -BetweenInvitations;

        private static FlyAlongText Text => LocalizationContainer.FlyAlongText;

        public bool CanInvite => (System.IsPilot && !FlightGlobals.ActiveVessel.isEVA || HighLogic.LoadedSceneIsEditor) &&
                                 Time.realtimeSinceStartup > _invitedAt + BetweenInvitations && StatusSystem.Singleton.PlayerStatusList.Keys.Any(FlyAlong.IsTogetherWith);

        public void Invite()
        {
            if (!CanInvite) return;

            var editor = HighLogic.LoadedSceneIsEditor ? EditorLogic.fetch : null;
            if (editor ? editor.ship.parts.Sum(p => p.CrewCapacity) < 2 : FreeCrew(null).Count == 0 && !(CanGetIn && FreeSeats(null) > 0))
            {
                Tell(editor ? Text.TooFewSeats : Text.NoRoom);
                return;
            }

            _invitedAt = Time.realtimeSinceStartup;
            System.MessageSender.SendRide(RideKind.Invite, editor ? Guid.Empty : FlightGlobals.ActiveVessel.id, null, craft: editor ? editor.shipNameField.text : FlightGlobals.ActiveVessel.GetDisplayName());
            Tell(Text.InvitationSent);
        }

        public void WasAsked(string player, Guid vesselId, string onFoot)
        {
            if (!System.IsPilot || FlightGlobals.ActiveVessel.id != vesselId)
            {
                System.MessageSender.SendRide(RideKind.Refuse, vesselId, player, refusal: RideRefusal.NobodyFlies);
                return;
            }

            Forget(player);
            var guest = _guests[player] = new Guest { OnFoot = onFoot, AskedAt = Time.realtimeSinceStartup, MayCome = !SettingsSystem.CurrentSettings.AskBeforeBoarding };
            if (guest.MayCome) return;

            System.MessageSender.SendRide(RideKind.PilotDecides, vesselId, player);
            string Countdown() => string.Format(Text.SecondsToAnswer, ControlRequest.SecondsLeft(guest.AskedAt, Time.realtimeSinceStartup));
            guest.Question = PopupDialog.SpawnPopupDialog(new Vector2(0.5f, 0.7f), new Vector2(0.5f, 0.7f),
                new MultiOptionDialog("LmpWantsAboard" + player, string.Format(Text.WantsToCome, player), Text.Title, HighLogic.UISkin,
                    new DialogGUILabel(Countdown, true),
                    new DialogGUIButton(Text.TakeAlong, () => guest.MayCome = true),
                    new DialogGUIButton(Text.NotNow, () => Refuse(player, RideRefusal.PilotSaysNo))),
                true, HighLogic.UISkin, false);
        }

        public void GotOut(string player, Guid vesselId)
        {
            if (!_guests.TryGetValue(player, out var guest) || _vessel != vesselId) return;

            _guests.Remove(player);
            CloseQuestion(guest);
            if (!guest.TakesSeat || !System.IsPilot || !IsAtSpaceCenter(FlightGlobals.ActiveVessel)) return;

            var kerbal = FlightGlobals.ActiveVessel.GetVesselCrew().FirstOrDefault(k => k.name == guest.Kerbal);
            if (kerbal != null) CrewSeats.GoHome(FlightGlobals.ActiveVessel, kerbal);
            if (LockSystem.LockQuery.KerbalLockBelongsToPlayer(guest.Kerbal, Me)) LockSystem.Singleton.ReleaseKerbalLock(guest.Kerbal, 0);
            if (kerbal != null) Tell(string.Format(Text.GotOut, player, guest.Kerbal));
        }

        public void Update()
        {
            if (_guests.Count == 0 && _vessel == Guid.Empty) return;

            var vessel = System.IsPilot ? FlightGlobals.ActiveVessel : null;
            if (vessel == null || vessel.id != _vessel)
            {
                foreach (var player in _guests.Keys.ToList())
                {
                    if (_guests[player].Kerbal != null) Forget(player);
                    else if (vessel == null) Refuse(player, RideRefusal.NobodyFlies);
                }

                _vessel = vessel == null ? Guid.Empty : vessel.id;
                return;
            }

            foreach (var player in _guests.Keys.ToList())
            {
                var guest = _guests[player];
                if (!StatusSystem.Singleton.PlayerStatusList.ContainsKey(player)) GotOut(player, _vessel);
                else if (guest.Kerbal == null) Decide(player, guest);
                else if (guest.TakesSeat && !guest.Sits) TakeSeat(vessel, player, guest);
            }
        }

        private void Decide(string player, Guest guest)
        {
            if (!guest.MayCome)
            {
                if (ControlRequest.SecondsLeft(guest.AskedAt, Time.realtimeSinceStartup) == 0) Refuse(player, RideRefusal.PilotSaysNo);
                return;
            }

            // The own kerbal would look like one that is free.
            if (System.OwnKerbal == null && FlightGlobals.ActiveVessel.GetVesselCrew().Count > 0 && Time.realtimeSinceStartup < guest.AskedAt + WaitForOwnKerbal) return;

            var offer = new RideOffer
            {
                IsAtSpaceCenter = IsAtSpaceCenter(FlightGlobals.ActiveVessel), CrewIsPaid = ToolingClient.Enabled, FreeSeats = FreeSeats(player), FreeCrew = FreeCrew(player),
                AtHome = KscWalkSystem.KerbalsAtHome().Where(k => !IsUsedByOther(k) && !IsPromised(k, player)).ToList()
            };
            var refusal = RidePolicy.Choose(offer, guest.OnFoot, player, System.Memory, out var kerbal, out var takesSeat);
            if (refusal != RideRefusal.None)
            {
                Refuse(player, refusal);
                Tell(string.Format(Text.OnlyWatches, player));
                return;
            }

            guest.Kerbal = kerbal;
            guest.TakesSeat = takesSeat;
            guest.PromisedAt = Time.realtimeSinceStartup;
            CloseQuestion(guest);
            LunaLog.Log($"[LMP]: {player} comes aboard as {kerbal}, takes a seat: {takesSeat}");
            System.MessageSender.SendRide(RideKind.Welcome, _vessel, player, kerbal);
            Tell(string.Format(Text.ComesAboard, player, kerbal));
        }

        /// <summary>
        /// The kerbal's lock says that nobody else uses it. A player on foot gives it back when the kerbal is no longer outside.
        /// </summary>
        private void TakeSeat(Vessel vessel, string player, Guest guest)
        {
            if (!IsAtSpaceCenter(vessel))
            {
                LunaLog.Log($"[LMP]: The vessel left before {guest.Kerbal} sat down");
                Forget(player);
                return;
            }

            if (!LockSystem.LockQuery.KerbalLockBelongsToPlayer(guest.Kerbal, Me))
            {
                LockSystem.Singleton.AcquireKerbalLock(guest.Kerbal);
                return;
            }

            if (!KscWalkSystem.KerbalsAtHome().Contains(guest.Kerbal)) return;

            guest.Sits = CrewSeats.Board(vessel, HighLogic.CurrentGame.CrewRoster[guest.Kerbal], System.OwnKerbal);
        }

        private void Refuse(string player, RideRefusal refusal)
        {
            System.MessageSender.SendRide(RideKind.Refuse, _vessel, player, refusal: refusal);
            Forget(player);
        }

        private void Forget(string player)
        {
            if (!_guests.TryGetValue(player, out var guest)) return;

            _guests.Remove(player);
            CloseQuestion(guest);
            if (guest.TakesSeat && !guest.Sits && LockSystem.LockQuery.KerbalLockBelongsToPlayer(guest.Kerbal, Me)) LockSystem.Singleton.ReleaseKerbalLock(guest.Kerbal, 0);
        }

        public void Clear()
        {
            foreach (var guest in _guests.Values) CloseQuestion(guest);
            _guests.Clear();
            _vessel = Guid.Empty;
        }

        private static void CloseQuestion(Guest guest)
        {
            if (guest.Question != null) guest.Question.Dismiss();
            guest.Question = null;
        }

        private static string Me => SettingsSystem.CurrentSettings.PlayerName;

        private static bool IsUsedByOther(string kerbal) => LockSystem.LockQuery.KerbalLockExists(kerbal) && !LockSystem.LockQuery.KerbalLockBelongsToPlayer(kerbal, Me);

        /// <summary>
        /// A player who does not arrive does not keep a kerbal for ever.
        /// </summary>
        private bool IsPromised(string kerbal, string toAnotherThan) => _guests.Any(g => g.Key != toAnotherThan && g.Value.Kerbal == kerbal &&
                                                                                       Time.realtimeSinceStartup < g.Value.PromisedAt + KeepSeat);

        private List<string> FreeCrew(string player) => FlightGlobals.ActiveVessel.GetVesselCrew()
            .OrderBy(k => k.type == ProtoCrewMember.KerbalType.Tourist).Select(k => k.name)
            .Where(k => k != System.OwnKerbal && (LockSystem.LockQuery.GetAvatarPlayer(k) ?? player) == player && !IsPromised(k, player)).ToList();

        private int FreeSeats(string player) => FlightGlobals.ActiveVessel.parts.Sum(p => Math.Max(0, p.CrewCapacity - p.protoModuleCrew.Count)) -
                                                _guests.Count(g => g.Key != player && g.Value.TakesSeat && !g.Value.Sits);

        private static bool CanGetIn => IsAtSpaceCenter(FlightGlobals.ActiveVessel) && !ToolingClient.Enabled;

        private static bool IsAtSpaceCenter(Vessel vessel) => vessel.situation == Vessel.Situations.PRELAUNCH ||
                                                              vessel.Landed && vessel.srfSpeed < 1 && KscWalkSystem.IsNearLaunchPad(vessel);

        private static void Tell(string text) => LunaScreenMsg.PostScreenMessage(text, 8f, ScreenMessageStyle.UPPER_CENTER);
    }
}
