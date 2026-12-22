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
        /// Seats the crew as in a received vessel with the same parts.
        /// </summary>
        public static void Apply(Vessel vessel, ProtoVessel received)
        {
            var changes = CrewSeating.Changes(Of(vessel), Of(received), AboardSystem.Singleton.OwnKerbal,
                kerbal => LockSystem.LockQuery.GetAvatarPlayer(kerbal) != null);
            if (changes.Count == 0) return;

            LunaLog.Log($"[LMP]: Crew of {vessel.vesselName} changed: " +
                        string.Join(", ", changes.Select(c => c.Seat == null ? $"{c.Kerbal} left" : $"{c.Kerbal} to part {c.Seat.Value.Part}")));
            foreach (var change in changes)
            {
                var kerbal = HighLogic.CurrentGame.CrewRoster[change.Kerbal];
                var part = change.Seat == null ? null : FindPart(vessel, change.Seat.Value.Part);
                if (kerbal != null && (part != null || change.Seat == null))
                    Move(vessel, kerbal, part, change.Seat?.Index ?? -1);
            }

            Vessel.CrewWasModified(vessel);
        }

        public static bool AreSame(ProtoVessel one, ProtoVessel other)
        {
            if (one == null) return false;
            var seats = Of(one);
            var others = Of(other);
            return seats.Count == others.Count && seats.All(s => others.TryGetValue(s.Key, out var seat) && seat.SameAs(s.Value));
        }

        /// <summary>
        /// Puts the kerbal of another player in the seat which that player reports. A kerbal without a player makes room.
        /// </summary>
        public static void Seat(Vessel vessel, ProtoCrewMember kerbal, CrewSeat seat)
        {
            var part = FindPart(vessel, seat.Part);
            if (part == null || !Of(vessel).TryGetValue(kerbal.name, out var now) || now.SameAs(seat)) return;

            var occupant = SeatAt(part, seat.Index)?.crew;
            if (occupant != null && LockSystem.LockQuery.GetAvatarPlayer(occupant.name) != null) return;

            Move(vessel, kerbal, part, seat.Index);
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
                foreach (var name in part.protoCrewNames)
                    seats[name] = new CrewSeat(part.flightID, -1);
            return seats;
        }

        private static void Move(Vessel vessel, ProtoCrewMember kerbal, Part to, int seatIndex)
        {
            var from = vessel.parts.FirstOrDefault(p => p.protoModuleCrew.Contains(kerbal));
            StandUp(kerbal);
            if (from != to)
            {
                // KSP makes the kerbal available and assigned again. The others would hear that from us, but it is not our news.
                var status = kerbal.rosterStatus;
                KerbalSystem.Singleton.SetKerbalStatusWithoutTriggeringEvent(kerbal, ProtoCrewMember.RosterStatus.Available);
                from?.RemoveCrewmember(kerbal);
                KerbalSystem.Singleton.SetKerbalStatusWithoutTriggeringEvent(kerbal, status);
                to?.AddCrewmember(kerbal);
                StandUp(kerbal);
            }

            var seat = SeatAt(to, seatIndex);
            var occupant = seat?.crew;
            if (occupant != null) StandUp(occupant);
            SitDown(kerbal, to, seat);
            if (occupant != null) SitDown(occupant, to, null);
            if (kerbal.seat == null) kerbal.seatIdx = seatIndex;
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
