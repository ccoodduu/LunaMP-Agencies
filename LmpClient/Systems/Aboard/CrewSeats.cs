using LmpClient.Systems.KerbalSys;
using LmpClient.Systems.Lock;
using LmpCommon.Aboard;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.Aboard
{
    /// <summary>
    /// Moves kerbals between the seats of a loaded vessel without building the vessel again.
    /// </summary>
    public static class CrewSeats
    {
        /// <summary>
        /// Seats the crew as in a received vessel with the same parts. False when somebody does not fit.
        /// </summary>
        public static bool Apply(Vessel vessel, ProtoVessel received)
        {
            // Only aboard we hear from the players where their kerbals are.
            var changes = CrewSeating.Changes(Of(vessel), Of(received), AboardSystem.Singleton.OwnKerbal,
                kerbal => vessel == FlightGlobals.ActiveVessel && IsPlayer(kerbal));
            if (changes.Count == 0) return true;

            LunaLog.Log($"[LMP]: Crew of {vessel.vesselName} changed: " +
                        string.Join(", ", changes.Select(c => c.Seat == null ? $"{c.Kerbal} left" : $"{c.Kerbal} to part {c.Seat.Value.Part}")));
            // All leave before the first one enters, so two kerbals can change places between full parts.
            foreach (var change in changes)
            {
                var kerbal = HighLogic.CurrentGame.CrewRoster[change.Kerbal];
                StandUp(kerbal);
                Leave(PartOf(vessel, kerbal), kerbal);
            }

            var fits = true;
            foreach (var change in changes)
            {
                var part = change.Seat == null ? null : FindPart(vessel, change.Seat.Value.Part);
                fits &= Enter(part, HighLogic.CurrentGame.CrewRoster[change.Kerbal], null) || change.Seat == null;
            }

            if (fits) Vessel.CrewWasModified(vessel);
            return fits;
        }

        /// <summary>
        /// The received vessel has the same parts, and nobody aboard who is not here
        /// </summary>
        public static bool BringsNothing(Vessel vessel, ProtoVessel received)
        {
            var parts = new HashSet<uint>(vessel.parts.Select(p => p.flightID));
            return parts.SetEquals(received.protoPartSnapshots.Select(p => p.flightID)) && Of(received).Keys.All(Of(vessel).ContainsKey);
        }

        public static bool AreSame(ProtoVessel one, ProtoVessel other)
        {
            if (one == null) return false;
            var seats = Of(one);
            var others = Of(other);
            return seats.Count == others.Count && seats.All(s => others.TryGetValue(s.Key, out var seat) && seat.SameAs(s.Value));
        }

        /// <summary>
        /// Puts the kerbal of another player in the seat which that player reports. A kerbal without a player makes room, also when
        /// the whole part is full. Nothing changes when there are only players.
        /// </summary>
        public static void Seat(Vessel vessel, ProtoCrewMember kerbal, CrewSeat report)
        {
            var part = FindPart(vessel, report.Part);
            if (part == null || !Of(vessel).TryGetValue(kerbal.name, out var now) || now.SameAs(report)) return;

            var seat = SeatAt(part, report.Index);
            var occupant = seat?.crew;
            if (occupant != null && IsPlayer(occupant.name)) return;

            var from = PartOf(vessel, kerbal);
            if (from == part && seat == null) return;

            ProtoCrewMember changesPlaces = null;
            if (from != part)
            {
                var crew = part.protoModuleCrew.OrderByDescending(k => k == occupant).Select(k => k.name).ToList();
                if (!CrewSeating.Fits(crew, part.CrewCapacity, IsPlayer, out var name)) return;
                changesPlaces = part.protoModuleCrew.Find(k => k.name == name);
            }

            StandUp(kerbal);
            if (from != part) Leave(from, kerbal);
            if (changesPlaces != null)
            {
                StandUp(changesPlaces);
                Leave(part, changesPlaces);
                Enter(from, changesPlaces, null);
            }
            else if (occupant != null)
            {
                StandUp(occupant);
            }

            if (from != part) Enter(part, kerbal, seat);
            else SitDown(kerbal, part, seat);
            if (occupant != null && occupant != changesPlaces) SitDown(occupant, part, null);
            if (kerbal.seat == null) kerbal.seatIdx = report.Index;
            Vessel.CrewWasModified(vessel);
        }

        public static Part FindPart(Vessel vessel, uint flightId) => vessel.parts.FirstOrDefault(p => p.flightID == flightId);

        public static CrewSeat Of(Vessel vessel, string kerbalName) =>
            kerbalName != null && Of(vessel).TryGetValue(kerbalName, out var seat) ? seat : new CrewSeat(0, -1);

        private static Dictionary<string, CrewSeat> Of(Vessel vessel)
        {
            var seats = new Dictionary<string, CrewSeat>();
            foreach (var part in vessel.parts)
                foreach (var kerbal in part.protoModuleCrew.Where(k => k != null))
                    seats[kerbal.name] = new CrewSeat(part.flightID, kerbal.seatIdx);
            return seats;
        }

        private static Dictionary<string, CrewSeat> Of(ProtoVessel vessel)
        {
            var seats = new Dictionary<string, CrewSeat>();
            foreach (var part in vessel.protoPartSnapshots)
                foreach (var name in part.protoCrewNames.Where(n => HighLogic.CurrentGame.CrewRoster[n] != null))
                    seats[name] = new CrewSeat(part.flightID, -1);
            return seats;
        }

        private static bool IsPlayer(string kerbalName) => LockSystem.LockQuery.GetAvatarPlayer(kerbalName) != null;

        private static Part PartOf(Vessel vessel, ProtoCrewMember kerbal) => vessel.parts.FirstOrDefault(p => p.protoModuleCrew.Contains(kerbal));

        /// <summary>
        /// KSP makes the kerbal available and then assigned again. The others would hear that from us, but it is not our news.
        /// </summary>
        private static void Leave(Part part, ProtoCrewMember kerbal)
        {
            var status = kerbal.rosterStatus;
            KerbalSystem.Singleton.SetKerbalStatusWithoutTriggeringEvent(kerbal, ProtoCrewMember.RosterStatus.Available);
            part?.RemoveCrewmember(kerbal);
            KerbalSystem.Singleton.SetKerbalStatusWithoutTriggeringEvent(kerbal, status);
        }

        private static bool Enter(Part part, ProtoCrewMember kerbal, InternalSeat seat)
        {
            var entered = part != null && part.AddCrewmember(kerbal);
            StandUp(kerbal);
            SitDown(kerbal, entered ? part : null, seat);
            return entered;
        }

        private static InternalSeat SeatAt(Part part, int index)
        {
            var seats = part?.internalModel?.seats;
            return seats != null && index >= 0 && index < seats.Count ? seats[index] : null;
        }

        private static void StandUp(ProtoCrewMember kerbal)
        {
            var seat = kerbal.seat;
            if (seat == null) return;
            // KSP destroys the body of a kerbal that leaves a seat, unless the seat does not know it.
            seat.kerbalRef = null;
            seat.internalModel.UnseatKerbalAt(seat);
        }

        private static void SitDown(ProtoCrewMember kerbal, Part part, InternalSeat seat)
        {
            var interior = part?.internalModel;
            if (interior != null) interior.SitKerbalAt(kerbal, seat ?? interior.GetNextAvailableSeat());

            var body = kerbal.KerbalRef;
            if (kerbal.seat == null)
            {
                if (body != null) Object.Destroy(body.gameObject);
                kerbal.KerbalRef = null;
            }
            else if (body == null)
            {
                kerbal.seat.SpawnCrew();
            }
            else
            {
                PutInSeat(body, kerbal.seat);
            }
        }

        public static void PutInSeat(Kerbal body, InternalSeat seat)
        {
            body.transform.SetParent(seat.seatTransform, true);
            body.transform.localPosition = seat.kerbalOffset;
            body.transform.localRotation = Quaternion.identity;
            body.InPart = seat.internalModel.part;
            seat.kerbalRef = body;
        }
    }
}
