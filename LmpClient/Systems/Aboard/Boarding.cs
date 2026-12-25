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
        private const float WaitForOwnKerbal = 3;

        /// <summary>
        /// The server may need this long to say that nobody else uses a kerbal. After that another one comes
        /// </summary>
        private const float WaitForLock = 2;

        /// <summary>
        /// A kerbal on foot, or its lock, may need this long to be free
        /// </summary>
        private const float WaitForKerbal = 60;

        private const float BetweenInvitations = 5;

        private class Guest
        {
            public Guid Vessel;
            public string OnFoot;
            public float AskedAt;

            public bool MayCome;
            public PopupDialog Question;

            /// <summary>
            /// Who the player is to be aboard, since when, and the kerbals that somebody else was faster to get
            /// </summary>
            public string Kerbal;
            public float ChosenAt;
            public readonly HashSet<string> Taken = new HashSet<string>();

            /// <summary>
            /// Whether the player knows it. From then on the kerbal is kept
            /// </summary>
            public bool IsWelcome;

            /// <summary>
            /// Whether the kerbal comes aboard only for this player, and whether it sits already
            /// </summary>
            public bool TakesSeat;
            public bool Sits;

            /// <summary>
            /// The vessel moved since the kerbal came
            /// </summary>
            public bool HasLeft;
        }

        private readonly Dictionary<string, Guest> _guests = new Dictionary<string, Guest>();
        private float _invitedAt = -BetweenInvitations;

        private static FlyAlongText Text => LocalizationContainer.FlyAlongText;

        #region Inviting

        public bool CanInvite => (System.IsPilot && !FlightGlobals.ActiveVessel.isEVA || HighLogic.LoadedSceneIsEditor) &&
                                 Time.realtimeSinceStartup > _invitedAt + BetweenInvitations && StatusSystem.Singleton.PlayerStatusList.Keys.Any(FlyAlong.IsTogetherWith);

        public void Invite()
        {
            if (!CanInvite) return;

            var editor = HighLogic.LoadedSceneIsEditor ? EditorLogic.fetch : null;
            var problem = editor ? editor.ship.parts.Sum(p => p.CrewCapacity) < 2 ? Text.TooFewSeats : null : WhyNoRoom();
            if (problem != null)
            {
                Tell(problem);
                return;
            }

            _invitedAt = Time.realtimeSinceStartup;
            System.MessageSender.SendRide(RideKind.Invite, editor ? Guid.Empty : FlightGlobals.ActiveVessel.id, null, craft: editor ? editor.shipNameField.text : FlightGlobals.ActiveVessel.GetDisplayName());
            Tell(Text.InvitationSent);
        }

        /// <summary>
        /// Null when there is a free kerbal or seat
        /// </summary>
        private string WhyNoRoom()
        {
            var vessel = FlightGlobals.ActiveVessel;
            if (FreeCrew(vessel, null).Count > 0) return null;
            if (!IsAtSpaceCenter(vessel)) return Text.NoRoomInFlight;
            if (ToolingClient.Enabled) return Text.NoRoomPaidCrew;
            return FreeSeats(vessel, null) > 0 ? null : Text.NoRoom;
        }

        #endregion

        public void WasAsked(string player, Guid vesselId, string onFoot)
        {
            if (!System.IsPilot || FlightGlobals.ActiveVessel.id != vesselId)
            {
                System.MessageSender.SendRide(RideKind.Refuse, vesselId, player, refusal: RideRefusal.NobodyFlies);
                return;
            }

            Forget(player);
            var guest = _guests[player] = new Guest
            {
                Vessel = vesselId, OnFoot = string.IsNullOrEmpty(onFoot) ? null : onFoot, AskedAt = Time.realtimeSinceStartup, MayCome = !SettingsSystem.CurrentSettings.AskBeforeBoarding
            };
            if (guest.MayCome) return;

            System.MessageSender.SendRide(RideKind.PilotDecides, vesselId, player);
            string Countdown() => string.Format(Text.SecondsToAnswer, ControlRequest.SecondsLeft(guest.AskedAt, Time.realtimeSinceStartup));
            guest.Question = PopupDialog.SpawnPopupDialog(new Vector2(0.5f, 0.7f), new Vector2(0.5f, 0.7f),
                new MultiOptionDialog("LmpWantsAboard" + player, string.Format(Text.WantsToCome, player), Text.Title, HighLogic.UISkin,
                    new DialogGUILabel(Countdown, true),
                    new DialogGUIButton(Text.TakeAlong, () => guest.MayCome = true),
                    new DialogGUIButton(Text.NotNow, () => Refuse(player, guest, RideRefusal.PilotSaysNo))),
                true, HighLogic.UISkin, false);
        }

        /// <param name="cameFor">The kerbal who came from the astronaut complex for this flight, or null. The controls can have changed hands since then, so
        /// this game may not know it</param>
        public void GotOut(string player, Guid vesselId, string cameFor)
        {
            var isKnown = _guests.TryGetValue(player, out var guest) && guest.Vessel == vesselId;
            if (isKnown)
            {
                if (guest.TakesSeat) cameFor = guest.Kerbal;
                Forget(player);
            }

            var vessel = System.IsPilot ? FlightGlobals.ActiveVessel : null;
            if (string.IsNullOrEmpty(cameFor) || vessel == null || vessel.id != vesselId) return;
            if (isKnown ? guest.HasLeft || !IsAtSpaceCenter(vessel) : vessel.situation != Vessel.Situations.PRELAUNCH) return;

            // With the camera key somebody else can be this kerbal now.
            var kerbal = vessel.GetVesselCrew().FirstOrDefault(k => k.name == cameFor);
            if (kerbal == null || (LockSystem.LockQuery.GetAvatarPlayer(cameFor) ?? player) != player) return;

            CrewSeats.GoHome(vessel, kerbal);
            if (LockSystem.LockQuery.KerbalLockBelongsToPlayer(cameFor, Me)) LockSystem.Singleton.ReleaseKerbalLock(cameFor, 0);
            Tell(string.Format(Text.GotOut, player, cameFor));
        }

        public void Update()
        {
            var vessel = System.IsPilot ? FlightGlobals.ActiveVessel : null;
            foreach (var player in _guests.Keys.ToList())
            {
                var guest = _guests[player];
                if (!StatusSystem.Singleton.PlayerStatusList.ContainsKey(player)) GotOut(player, guest.Vessel, null);
                else if (vessel == null || vessel.id != guest.Vessel)
                {
                    if (guest.IsWelcome) Forget(player);
                    else Refuse(player, guest, RideRefusal.NobodyFlies);
                }
                else
                {
                    guest.HasLeft |= guest.IsWelcome && !IsAtSpaceCenter(vessel);
                    if (guest.Kerbal == null) Choose(vessel, player, guest);
                    else if (!guest.IsWelcome) WelcomeWhenFree(player, guest);
                    else if (guest.TakesSeat && !guest.Sits) TakeSeat(vessel, player, guest);
                }
            }
        }

        private void Choose(Vessel vessel, string player, Guest guest)
        {
            if (!guest.MayCome)
            {
                if (ControlRequest.SecondsLeft(guest.AskedAt, Time.realtimeSinceStartup) == 0) Refuse(player, guest, RideRefusal.PilotSaysNo);
                return;
            }

            // The own kerbal would look like one that is free.
            if (System.OwnKerbal == null && vessel.GetVesselCrew().Count > 0 && Time.realtimeSinceStartup < guest.AskedAt + WaitForOwnKerbal) return;

            CloseQuestion(guest);
            var offer = new RideOffer
            {
                IsAtSpaceCenter = IsAtSpaceCenter(vessel), CrewIsPaid = ToolingClient.Enabled, FreeSeats = FreeSeats(vessel, player), FreeCrew = FreeCrew(vessel, player),
                AtHome = KscWalkSystem.KerbalsAtHome().Where(k => !IsUsedByOther(k) && !IsPromised(k, player) && !guest.Taken.Contains(k)).ToList()
            };
            var refusal = RidePolicy.Choose(offer, guest.OnFoot, player, System.Memory, out var kerbal, out var takesSeat);
            if (refusal != RideRefusal.None)
            {
                Refuse(player, guest, refusal);
                Tell(string.Format(Text.OnlyWatches, player));
                return;
            }

            guest.Kerbal = kerbal;
            guest.TakesSeat = takesSeat;
            guest.ChosenAt = Time.realtimeSinceStartup;
            if (takesSeat && kerbal != guest.OnFoot) LockSystem.Singleton.AcquireKerbalLock(kerbal);
            WelcomeWhenFree(player, guest);
        }

        /// <summary>
        /// A kerbal from the astronaut complex is only promised when the server says that nobody else uses it. The kerbal of a player on foot is the player's.
        /// </summary>
        private void WelcomeWhenFree(string player, Guest guest)
        {
            if (guest.TakesSeat && guest.Kerbal != guest.OnFoot && !LockSystem.LockQuery.KerbalLockBelongsToPlayer(guest.Kerbal, Me))
            {
                if (!IsUsedByOther(guest.Kerbal) && Time.realtimeSinceStartup < guest.ChosenAt + WaitForLock) return;

                LunaLog.Log($"[LMP]: Somebody else uses {guest.Kerbal}, so {player} gets another kerbal");
                guest.Taken.Add(guest.Kerbal);
                guest.Kerbal = null;
                return;
            }

            guest.IsWelcome = true;
            guest.ChosenAt = Time.realtimeSinceStartup;
            LunaLog.Log($"[LMP]: {player} comes aboard as {guest.Kerbal}, takes a seat: {guest.TakesSeat}");
            System.MessageSender.SendRide(RideKind.Welcome, guest.Vessel, player, guest.Kerbal, fromHome: guest.TakesSeat);
            Tell(string.Format(Text.ComesAboard, player, guest.Kerbal));
        }

        private void TakeSeat(Vessel vessel, string player, Guest guest)
        {
            if (!IsAtSpaceCenter(vessel) || Time.realtimeSinceStartup > guest.ChosenAt + WaitForKerbal)
            {
                LunaLog.Log($"[LMP]: {guest.Kerbal} did not get a seat for {player} in time");
                Refuse(player, guest, RideRefusal.HasLeft);
                return;
            }

            // The player gives the lock back when the own kerbal is no longer outside.
            if (!LockSystem.LockQuery.KerbalLockBelongsToPlayer(guest.Kerbal, Me))
            {
                if (!LockSystem.LockQuery.KerbalLockExists(guest.Kerbal)) LockSystem.Singleton.AcquireKerbalLock(guest.Kerbal);
                return;
            }

            if (KscWalkSystem.KerbalsAtHome().Contains(guest.Kerbal))
                guest.Sits = CrewSeats.Board(vessel, HighLogic.CurrentGame.CrewRoster[guest.Kerbal], System.OwnKerbal);
        }

        private void Refuse(string player, Guest guest, RideRefusal refusal)
        {
            System.MessageSender.SendRide(RideKind.Refuse, guest.Vessel, player, refusal: refusal);
            Forget(player);
        }

        private void Forget(string player)
        {
            if (!_guests.TryGetValue(player, out var guest)) return;

            _guests.Remove(player);
            CloseQuestion(guest);
            if (guest.TakesSeat && !guest.Sits && guest.Kerbal != null && LockSystem.LockQuery.KerbalLockBelongsToPlayer(guest.Kerbal, Me))
                LockSystem.Singleton.ReleaseKerbalLock(guest.Kerbal, 0);
        }

        public void Clear()
        {
            foreach (var guest in _guests.Values) CloseQuestion(guest);
            _guests.Clear();
        }

        private static void CloseQuestion(Guest guest)
        {
            if (guest.Question) guest.Question.Dismiss();
            guest.Question = null;
        }

        private static string Me => SettingsSystem.CurrentSettings.PlayerName;

        private static bool IsUsedByOther(string kerbal) => LockSystem.LockQuery.KerbalLockExists(kerbal) && !LockSystem.LockQuery.KerbalLockBelongsToPlayer(kerbal, Me);

        /// <summary>
        /// A player who does not arrive does not keep a kerbal for ever.
        /// </summary>
        private bool IsPromised(string kerbal, string toAnotherThan) => _guests.Any(g => g.Key != toAnotherThan && g.Value.Kerbal == kerbal &&
                                                                                       Time.realtimeSinceStartup < g.Value.ChosenAt + RidePolicy.KeepSeat);

        private List<string> FreeCrew(Vessel vessel, string player) => vessel.GetVesselCrew()
            .OrderBy(k => k.type == ProtoCrewMember.KerbalType.Tourist).Select(k => k.name)
            .Where(k => k != System.OwnKerbal && (LockSystem.LockQuery.GetAvatarPlayer(k) ?? player) == player && !IsPromised(k, player)).ToList();

        private int FreeSeats(Vessel vessel, string player) => vessel.parts.Sum(p => Math.Max(0, p.CrewCapacity - p.protoModuleCrew.Count)) -
                                                               _guests.Count(g => g.Key != player && g.Value.TakesSeat && !g.Value.Sits);

        private static bool IsAtSpaceCenter(Vessel vessel) => vessel.situation == Vessel.Situations.PRELAUNCH ||
                                                              vessel.Landed && vessel.srfSpeed < 1 && KscWalkSystem.IsNearLaunchPad(vessel);

        private static void Tell(string text) => LunaScreenMsg.PostScreenMessage(text, 8f, ScreenMessageStyle.UPPER_CENTER);
    }
}
