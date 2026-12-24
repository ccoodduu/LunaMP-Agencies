using LmpClient.Systems.KerbalSys;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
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
        /// Seats the crew as in a received vessel with the same parts, and takes the experiments that somebody brought from outside. False when
        /// the copy has to be loaded, because somebody does not fit or more is different.
        /// </summary>
        public static bool Apply(Vessel vessel, ProtoVessel received)
        {
            // Only aboard we hear from the players where their kerbals are.
            var changes = CrewSeating.Changes(Of(vessel), Of(received), AboardSystem.Singleton.OwnKerbal,
                kerbal => vessel == FlightGlobals.ActiveVessel && IsPlayer(kerbal));
            if (changes.Count == 0) return true;

            var before = Of(vessel);
            var boarded = changes.Where(c => c.Seat != null && !before.ContainsKey(c.Kerbal)).Select(c => c.Seat.Value.Part).Distinct().ToList();
            if (boarded.Count > 0)
            {
                foreach (var part in boarded.Select(id => FindPart(vessel, id)).Where(p => p != null))
                    TakeExperiments(part, received.protoPartSnapshots.Find(p => p.flightID == part.flightID));
                // Before it came in, the kerbal can have moved experiments or cargo on the hull.
                if (!Cargo(vessel.BackupVessel()).SetEquals(Cargo(received))) return false;
            }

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
        /// A kerbal on EVA is in no other vessel. The player who goes outside sends the kerbal, but the pilot sends the vessel and can
        /// do so before that news arrives. True for a kerbal outside a vessel that this player can see.
        /// </summary>
        public static bool KeepOutside(ProtoVessel received)
        {
            var isSeen = false;
            var others = FlightGlobals.Vessels.Where(v => v != null && v.id != received.vesselID).ToList();
            if (received.vesselType == VesselType.EVA)
            {
                var mission = received.protoPartSnapshots[0].missionID;
                var outside = Of(received).Keys;
                foreach (var vessel in others.Where(v => !v.isEVA))
                {
                    if (!vessel.loaded) TakeOut(vessel.protoVessel, mission, outside);
                    else if (vessel.parts.Any(p => p.missionID == mission))
                    {
                        isSeen = true;
                        foreach (var kerbal in vessel.GetVesselCrew().Where(k => outside.Contains(k.name) && !IsKerbal(PartOf(vessel, k)?.partInfo.name)).ToList())
                            GoOutside(vessel, kerbal);
                    }
                }
            }
            else
            {
                foreach (var eva in others.Where(v => v.isEVA))
                    TakeOut(received, eva.loaded ? eva.rootPart.missionID : eva.protoVessel.protoPartSnapshots[0].missionID, eva.GetVesselCrew().Select(k => k.name).ToList());
            }

            return isSeen;
        }

        /// <summary>
        /// In a command seat the kerbal on EVA is a part of the vessel
        /// </summary>
        private static bool IsKerbal(string partName) => partName?.StartsWith("kerbalEVA") == true;

        /// <param name="mission">KSP gives a kerbal on EVA the mission of the part it left. The name is not enough: agencies can have the same ones</param>
        private static void TakeOut(ProtoVessel vessel, uint mission, ICollection<string> outside)
        {
            if (vessel == null || vessel.protoPartSnapshots.All(p => p.missionID != mission)) return;

            foreach (var part in vessel.protoPartSnapshots.Where(p => !IsKerbal(p.partName)))
                for (var i = part.protoCrewNames.Count - 1; i >= 0; i--)
                {
                    if (!outside.Contains(part.protoCrewNames[i])) continue;
                    LunaLog.Log($"[LMP]: {part.protoCrewNames[i]} is outside, not in {vessel.vesselName}");
                    // KSP keeps the crew of a stored vessel twice.
                    var kerbal = part.protoModuleCrew[i];
                    part.RemoveCrew(i);
                    vessel.RemoveCrew(kerbal);
                }
        }

        private static void GoOutside(Vessel vessel, ProtoCrewMember kerbal)
        {
            LunaLog.Log($"[LMP]: {kerbal.name} left {vessel.vesselName} for an EVA");
            StandUp(kerbal);
            Leave(PartOf(vessel, kerbal), kerbal);
            SitDown(kerbal, null, null);
            Vessel.CrewWasModified(vessel);
        }

        /// <summary>
        /// The player who updates a vessel decides about it: the parts, the fuel, the maneuvers. From a copy that another player sends, this
        /// game only takes the kerbals who came aboard, with the experiments they brought. False when the copy has to be loaded, because it
        /// brings parts or a kerbal in a part that this game does not have, as after a docking.
        /// </summary>
        public static bool KeepOwn(Vessel vessel, ProtoVessel received)
        {
            // All vessels of this player: the part that was boarded, or others with their crew, can have left since the copy was made.
            var own = FlightGlobals.VesselsLoaded.Where(v => LockSystem.LockQuery.UpdateLockBelongsToPlayer(v.id, SettingsSystem.CurrentSettings.PlayerName)).ToList();
            var aboard = new HashSet<string>(own.SelectMany(v => v.GetVesselCrew()).Select(k => k.name));
            var arrivals = received.protoPartSnapshots.SelectMany(p => p.protoCrewNames
                .Where(name => HighLogic.CurrentGame.CrewRoster[name] != null && !aboard.Contains(name))
                .Select(name => new
                {
                    Kerbal = HighLogic.CurrentGame.CrewRoster[name],
                    Part = own.Select(v => FindPart(v, p.flightID)).FirstOrDefault(part => part != null),
                    Copy = p
                })).ToList();
            if (arrivals.Count == 0)
                return new HashSet<uint>(vessel.parts.Select(p => p.flightID)).SetEquals(received.protoPartSnapshots.Select(p => p.flightID));
            if (arrivals.GroupBy(a => a.Part).Any(a => a.Key == null || a.Key.protoModuleCrew.Count + a.Count() > a.Key.CrewCapacity)) return false;

            foreach (var arrival in arrivals)
            {
                LunaLog.Log($"[LMP]: {arrival.Kerbal.name} came aboard {vessel.vesselName}");
                // The body outside is destroyed at the end of this frame.
                arrival.Kerbal.KerbalRef = null;
                Enter(arrival.Part, arrival.Kerbal, null);
                TakeExperiments(arrival.Part, arrival.Copy);
                LockSystem.Singleton.AcquireKerbalLock(arrival.Kerbal.name, true);
            }

            // That sends the vessel. The copy replaced ours on the server and for the others.
            foreach (var boarded in arrivals.Select(a => a.Part.vessel).Concat(new[] { vessel }).Distinct().ToList()) Vessel.CrewWasModified(boarded);
            return true;
        }

        private static void TakeExperiments(Part part, ProtoPartSnapshot copy)
        {
            var container = part.FindModuleImplementing<ModuleScienceContainer>();
            var brought = copy.FindModule(nameof(ModuleScienceContainer))?.moduleValues.GetNodes("ScienceData") ?? new ConfigNode[0];
            foreach (var data in brought.Select(node => new ScienceData(node)))
                if (container != null && !container.HasData(data)) container.AddData(data);
        }

        /// <summary>
        /// What a kerbal outside can take from a part and put into one: experiments, and parts in the inventories
        /// </summary>
        private static HashSet<string> Cargo(ProtoVessel vessel) => new HashSet<string>(vessel.protoPartSnapshots.SelectMany(p => p.modules.SelectMany(m =>
            m.moduleValues.GetNodes("ScienceData").Select(data => $"{p.flightID} {data.GetValue("subjectID")}")
                .Concat((m.moduleValues.GetNode("STOREDPARTS")?.GetNodes("STOREDPART") ?? new ConfigNode[0])
                    .Select(stored => $"{p.flightID} {stored.GetValue("slotIndex")} {stored.GetValue("partName")} {stored.GetValue("quantity")}")))));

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

        /// <summary>
        /// A kerbal from the astronaut complex takes a free seat, in the part of the other kerbal if possible.
        /// </summary>
        public static bool Board(Vessel vessel, ProtoCrewMember kerbal, string beside)
        {
            var part = vessel.parts.Where(p => p.protoModuleCrew.Count < p.CrewCapacity).OrderByDescending(p => p.protoModuleCrew.Any(k => k.name == beside)).FirstOrDefault();
            if (!Enter(part, kerbal, null)) return false;

            LunaLog.Log($"[LMP]: {kerbal.name} came aboard {vessel.vesselName} at the space center");
            Vessel.CrewWasModified(vessel);
            return true;
        }

        public static void GoHome(Vessel vessel, ProtoCrewMember kerbal)
        {
            LunaLog.Log($"[LMP]: {kerbal.name} got out of {vessel.vesselName} before the launch");
            StandUp(kerbal);
            // KSP makes the kerbal available with this, and the others hear of it.
            PartOf(vessel, kerbal)?.RemoveCrewmember(kerbal);
            SitDown(kerbal, null, null);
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
                // The camera inside hangs on the body whose eyes it shows, and goes with it.
                var camera = CameraManager.Instance;
                if (body != null && camera.currentCameraMode == CameraManager.CameraMode.IVA && camera.IVACameraActiveKerbal == body) camera.SetCameraFlight();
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
