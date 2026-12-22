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
        /// Puts a kerbal that is aboard in the given seat.
        /// </summary>
        public static void Seat(Vessel vessel, ProtoCrewMember kerbal, CrewSeat seat)
        {
            var part = FindPart(vessel, seat.Part);
            if (part == null || !Of(vessel).TryGetValue(kerbal.name, out var now) || now.SameAs(seat)) return;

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
            var body = kerbal.KerbalRef;
            // KSP destroys the body of a kerbal that leaves a seat, unless the seat does not know it.
            if (kerbal.seat != null) kerbal.seat.kerbalRef = null;

            if (from != null && from == to)
            {
                if (to.internalModel == null) return;
                to.internalModel.UnseatKerbal(kerbal);
            }
            else
            {
                from?.RemoveCrewmember(kerbal);
                if (to != null && !to.AddCrewmemberAt(kerbal, seatIndex)) to.AddCrewmember(kerbal);
            }

            var interior = to?.internalModel;
            if (interior != null && kerbal.seat == null &&
                !(seatIndex >= 0 && seatIndex < interior.seats.Count && interior.SitKerbalAt(kerbal, interior.seats[seatIndex])))
                interior.SitKerbalAt(kerbal, interior.GetNextAvailableSeat());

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
