using LmpCommon.Enums;
using LmpCommon.Logbook;
using LmpCommon.Message.Data.Vessel;
using Server.Client;
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Server.System
{
    /// <summary>
    /// Reads the messages that pass through the server and finds what belongs in the mission log.
    /// </summary>
    public static class MissionWatcher
    {
        private static readonly TimeSpan BounceTime = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan TimeUntilDead = TimeSpan.FromSeconds(5);
        private static readonly string[] Standing = { "LANDED", "SPLASHED", "PRELAUNCH" };
        private static readonly string[] NoCraft = { "Debris", "EVA", "Flag", "SpaceObject", "Unknown", "DroppedPart", "DeployedSciencePart", "DeployedScienceController", "DeployedGroundPart" };
        private static readonly Regex KerbalState = new Regex(@"^\s*state\s*=\s*(\w+)", RegexOptions.Multiline | RegexOptions.Compiled);

        private class Flight
        {
            public string Situation;
            /// <summary>Where it stood last, and until when</summary>
            public string Ground;
            public DateTime LeftGround;
        }

        private static readonly ConcurrentDictionary<string, bool> MaybeDead = new ConcurrentDictionary<string, bool>();
        private static readonly ConcurrentDictionary<Guid, Flight> Flights = new ConcurrentDictionary<Guid, Flight>();

        /// <summary>
        /// Call before the vessel in the store changes: the first time its situation there is what we compare with.
        /// </summary>
        public static void Updated(ClientStructure client, VesselUpdateMsgData update)
        {
            var kind = Change(update.VesselId, update.Type, update.Situation, update.BodyName, DateTime.UtcNow);
            if (kind == null) return;
            var entry = Entry(client, kind.Value, update.GameTime);
            entry.Subject = update.Name;
            entry.Body = update.BodyName;
            MissionLogSystem.Add(entry);
        }

        internal static MissionLogKind? Change(Guid vesselId, string type, string situation, string body, DateTime now)
        {
            var flight = Flights.GetOrAdd(vesselId, id => new Flight { Situation = StoredField(id, "sit") ?? situation });
            lock (flight)
            {
                var before = flight.Situation;
                if (before == situation) return null;
                flight.Situation = situation;
                if (Standing.Contains(before) && !Standing.Contains(situation)) (flight.Ground, flight.LeftGround) = (body, now);
                if (before == "PRELAUNCH") return MissionLogKind.Launch;
                var landed = !Standing.Contains(before) && Standing.Contains(situation);
                var bounced = flight.Ground == body && now - flight.LeftGround < BounceTime;
                return landed && !bounced && body != MissionRecords.Body && !NoCraft.Contains(type) ? MissionLogKind.Landing : (MissionLogKind?)null;
            }
        }

        public static void Moved(ClientStructure client, VesselPositionMsgData position)
        {
            if (position.BodyName != MissionRecords.Body) return;
            var v = position.VelocityVector;
            MissionLogSystem.AddRecord(position.LatLonAlt[2], Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]), (kind, step) =>
            {
                if (LockSystem.LockQuery.GetControlLockOwner(position.VesselId) != client.PlayerName) return null;
                var entry = Entry(client, kind, position.GameTime);
                entry.Subject = StoredField(position.VesselId, "name") ?? "";
                entry.Body = position.BodyName;
                entry.Value = step;
                return entry;
            });
        }

        /// <summary>
        /// The entry of a docking, or null. Ask before the server acts on the message. The games of both players may send one: the second time the
        /// coupled vessel is waiting for the merged one, or gone.
        /// </summary>
        public static MissionLogEntry Docking(ClientStructure client, VesselCoupleMsgData couple)
        {
            if (couple.Trigger != (int)CoupleTrigger.DockingNode || !VesselStoreSystem.VesselExists(couple.CoupledVesselId) ||
                CouplingSystem.IsWaiting(couple.CoupledVesselId) || CouplingSystem.IsWaiting(couple.VesselId)) return null;
            var pilots = new[] { couple.VesselId, couple.CoupledVesselId }.Select(id => LockSystem.LockQuery.GetControlLockOwner(id));
            var entry = Entry(client, MissionLogKind.Docking, couple.GameTime);
            entry.OtherPlayer = pilots.FirstOrDefault(pilot => !string.IsNullOrEmpty(pilot) && pilot != client.PlayerName) ?? "";
            entry.Subject = StoredField(couple.CoupledVesselId, "name") ?? "";
            entry.OtherVessel = StoredField(couple.VesselId, "name") ?? "";
            return entry;
        }

        /// <summary>
        /// Call before the file of the kerbal changes. A game that loads reports its crews as missing until it has their vessels, so
        /// only a kerbal who is still gone after a while is dead.
        /// </summary>
        public static void KerbalChanged(ClientStructure client, string kerbal, string file, string after)
        {
            if (!IsDead(after) || !FileHandler.FileExists(file) || IsDead(FileHandler.ReadFileText(file)) || !MaybeDead.TryAdd(file, true)) return;
            var entry = Entry(client, MissionLogKind.Death, WarpSystem.GetUniversalTime(client.Subspace));
            entry.Subject = kerbal;
            _ = Task.Run(async () =>
            {
                await Task.Delay(TimeUntilDead);
                MaybeDead.TryRemove(file, out _);
                if (!FileHandler.FileExists(file) || !IsDead(FileHandler.ReadFileText(file))) return;
                MissionLogSystem.Add(entry);
                FirstMissionSystem.Lost(kerbal);
            });
        }

        private static bool IsDead(string kerbal)
        {
            var state = KerbalState.Match(kerbal).Groups[1].Value;
            return state == "Dead" || state == "Missing";
        }

        private static MissionLogEntry Entry(ClientStructure client, MissionLogKind kind, double time) =>
            new MissionLogEntry { Kind = kind, Time = time, Player = client.PlayerName, Agency = client.AgencyId };

        private static string StoredField(Guid vesselId, string field) =>
            VesselStoreSystem.CurrentVessels.TryGetValue(vesselId, out var vessel) ? vessel.Fields.GetSingle(field)?.Value : null;
    }
}
