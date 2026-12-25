using LmpCommon.Enums;
using LmpCommon.Message.Data.Logbook;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Server;
using LmpCommon.Missions;
using Newtonsoft.Json;
using Server.Agency;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Server.System
{
    /// <summary>
    /// Ticks off the first missions from the messages that pass through the server. See docs/design/first-missions.md
    /// </summary>
    public static class FirstMissionSystem
    {
        /// <summary>
        /// Flights that give no news are looked at again after this time: a kerbal can have changed over, or a friend come aboard
        /// </summary>
        private static readonly TimeSpan LookAgain = TimeSpan.FromSeconds(6);

        private class Flight
        {
            public double Height;
            public double Speed;
            /// <summary>What was the same when somebody last looked, and when that was</summary>
            public string Looked;
            public DateTime LookedAt;
        }

        private static readonly object Lock = new object();
        private static Dictionary<Guid, MissionBook> _books = new Dictionary<Guid, MissionBook>();
        private static readonly Dictionary<Guid, Flight> Flights = new Dictionary<Guid, Flight>();
        private static readonly FlightWatch Watch = new FlightWatch();
        private static readonly Dictionary<string, string> StandsOn = new Dictionary<string, string>();
        private static readonly Regex TypeOfVessel = new Regex(@"^\s*type\s*=\s*(\w+)", RegexOptions.Multiline | RegexOptions.Compiled);
        private static bool _changed;

        private static string FilePath => Path.Combine(ServerContext.UniverseDirectory, "Missions.json");

        public static void Load()
        {
            lock (Lock)
            {
                _books = LogbookFile.Read<Dictionary<Guid, MissionBook>>(FilePath);
                _changed = false;
            }
        }

        public static void Save()
        {
            lock (Lock)
            {
                if (!_changed) return;
                foreach (var gone in _books.Keys.Where(id => id != Guid.Empty && !AgencyStore.Agencies.ContainsKey(id)).ToArray()) _books.Remove(gone);
                AgencyVesselMap.AtomicWrite(FilePath, JsonConvert.SerializeObject(_books, Formatting.Indented));
                _changed = false;
            }
        }

        /// <summary>
        /// Called for every position of every vessel, so it only remembers.
        /// </summary>
        public static void Moved(VesselPositionMsgData position)
        {
            var v = position.VelocityVector;
            lock (Lock)
            {
                var flight = FlightOf(position.VesselId);
                flight.Height = Math.Max(flight.Height, position.LatLonAlt[2]);
                flight.Speed = Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
            }
        }

        public static void Updated(ClientStructure client, VesselUpdateMsgData update)
        {
            lock (Lock)
            {
                var flight = FlightOf(update.VesselId);
                var height = flight.Height;
                flight.Height = 0;
                var looks = $"{update.Situation} {update.BodyName} {update.Type} {height >= FlightWatch.High} {height >= FlightWatch.VeryHigh} {height >= FlightWatch.SpaceBegins}";
                var isDriving = update.Situation == "LANDED" && flight.Speed > 1;
                // A game also reports the craft near its own that nobody controls.
                if (!LockSystem.LockQuery.ControlLockBelongsToPlayer(update.VesselId, client.PlayerName)) return;
                StandsOn[client.PlayerName] = update.Situation == "LANDED" ? update.BodyName : null;
                var now = DateTime.UtcNow;
                if (looks == flight.Looked && !isDriving && now - flight.LookedAt < LookAgain) return;

                flight.Looked = looks;
                flight.LookedAt = now;
                Take(NewsOf(client, update.VesselId, update.Type, update.Situation, update.BodyName, height, flight.Speed), Deed.None, update.GameTime);
            }
        }

        /// <summary>
        /// The two ships as they are before they become one, for <see cref="Docked"/>.
        /// </summary>
        public static FlightNews[] BeforeDocking(ClientStructure client, VesselCoupleMsgData couple) => new[] { couple.VesselId, couple.CoupledVesselId }
            .Select(id => NewsOf(client, id, Field(id, "type"), "DOCKED", BodyOf(id), 0, 0)).ToArray();

        public static void Docked(FlightNews[] ships, double time)
        {
            lock (Lock)
            {
                var deeds = ships.Any(s => s.Type == "Station") ? Deed.Dock | Deed.DockToStation : Deed.Dock;
                var players = ships.SelectMany(s => s.Players).Distinct().OrderBy(p => p).ToArray();
                foreach (var ship in ships)
                {
                    ship.Players = players;
                    Take(ship, deeds, time);
                }
            }
        }

        /// <summary>
        /// A vessel that the server did not know before. A flag only says the number of its planet, but it is where the kerbal of the player stands.
        /// </summary>
        public static void NewVessel(ClientStructure client, VesselProtoMsgData vessel)
        {
            lock (Lock)
            {
                if (!StandsOn.TryGetValue(client.PlayerName, out var body) || body != FlightWatch.Moon) return;
                if (TypeOfVessel.Match(Encoding.UTF8.GetString(vessel.Data, 0, vessel.NumBytes)).Groups[1].Value != "Flag") return;
                var players = new[] { client.PlayerName };
                Tick(players, book => book.Tick(Deed.FlagOnMun, Deed.None, players, WarpSystem.GetUniversalTime(client.Subspace)));
            }
        }

        /// <summary>
        /// KSP only recovers what stands or swims on Kerbin, and a player can be faster than the news of the landing. Call it while the vessel is still in the store.
        /// </summary>
        public static void Recovered(ClientStructure client, Guid vesselId)
        {
            if (!VesselStoreSystem.VesselExists(vesselId)) return;
            lock (Lock) Take(NewsOf(client, vesselId, Field(vesselId, "type"), "LANDED", FlightWatch.Home, 0, 0), Deed.None, WarpSystem.GetUniversalTime(client.Subspace));
        }

        /// <summary>
        /// Its crew died with it, except for who is in another piece of it. Call it while the vessel is still in the store.
        /// </summary>
        public static void Destroyed(Guid vesselId)
        {
            var alive = new HashSet<string>(VesselStoreSystem.CurrentVessels.Where(v => v.Key != vesselId).SelectMany(v => CrewOf(v.Value).Select(k => k.Key)));
            if (VesselStoreSystem.CurrentVessels.TryGetValue(vesselId, out var vessel)) Lost(CrewOf(vessel).Select(k => k.Key).Where(k => !alive.Contains(k)).ToArray());
        }

        public static void Lost(params string[] kerbals)
        {
            if (kerbals.Length == 0) return;
            lock (Lock)
            {
                foreach (var book in _books.Values) book.Lose(kerbals);
                _changed = true;
            }
        }

        public static void Forget(Guid vesselId)
        {
            lock (Lock)
            {
                Flights.Remove(vesselId);
                Watch.Forget(vesselId);
            }
        }

        public static void Change(ClientStructure client, LogbookMissionTickMsgData change)
        {
            lock (Lock)
            {
                if (!BookOf(client.AgencyId).Set((MissionId)change.Mission, change.Step, change.Done, client.PlayerName, WarpSystem.GetUniversalTime(client.Subspace))) return;
                _changed = true;
            }

            SendToMembers(client.AgencyId);
        }

        public static void SendTo(ClientStructure client)
        {
            var message = ServerContext.ServerMessageFactory.CreateNewMessageData<LogbookMissionsMsgData>();
            lock (Lock) message.Ticks = _books.TryGetValue(client.AgencyId, out var book) ? book.Ticks() : new MissionTick[0];
            MessageQueuer.SendToClient<LogbookSrvMsg>(client, message);
        }

        private static void Take(FlightNews news, Deed more, double time)
        {
            var seen = Watch.See(news, DateTime.UtcNow);
            foreach (var together in seen.Where(s => !ReferenceEquals(s.Players, news.Players)))
                Tick(together.Players, book => book.Tick(together.Deeds, Deed.None, together.Players, time));

            var deeds = seen.Where(s => ReferenceEquals(s.Players, news.Players)).Aggregate(more, (all, s) => all | s.Deeds);
            Tick(news.Players, book => book.Fly(news, deeds, time));
        }

        /// <summary>
        /// Each agency that took part has its own book.
        /// </summary>
        private static void Tick(IEnumerable<string> players, Func<MissionBook, List<MissionTick>> write)
        {
            foreach (var agency in players.Select(ClientRetriever.GetClientByName).Where(c => c != null).Select(c => c.AgencyId).Distinct().ToArray())
            {
                var book = BookOf(agency);
                var before = book.Kerbals.Count;
                var ticks = write(book);
                _changed |= ticks.Count > 0 || before > 0 || book.Kerbals.Count > 0;
                if (ticks.Count == 0) continue;

                foreach (var tick in ticks) LunaLog.Normal($"First missions: {tick.Players} did step {tick.Step + 1} of {tick.Mission}");
                SendToMembers(agency);
            }
        }

        private static void SendToMembers(Guid agency)
        {
            foreach (var member in ClientRetriever.GetAuthenticatedClients().Where(c => c.AgencyId == agency)) SendTo(member);
        }

        private static MissionBook BookOf(Guid agency) => _books.TryGetValue(agency, out var book) ? book : _books[agency] = new MissionBook();

        private static Flight FlightOf(Guid vesselId) => Flights.TryGetValue(vesselId, out var flight) ? flight : Flights[vesselId] = new Flight();

        private static FlightNews NewsOf(ClientStructure client, Guid vesselId, string type, string situation, string body, double height, double speed)
        {
            var news = new FlightNews
            {
                Vessel = vesselId, Type = type ?? string.Empty, Situation = situation ?? string.Empty, Body = body ?? string.Empty, Height = height, Speed = speed,
                Pilot = LockSystem.LockQuery.GetControlLockOwner(vesselId) ?? client.PlayerName
            };
            if (VesselStoreSystem.CurrentVessels.TryGetValue(vesselId, out var vessel))
                foreach (var kerbal in CrewOf(vessel)) news.Crew[kerbal.Key] = kerbal.Value;

            // Who only watches is no kerbal aboard.
            news.Players = news.Crew.Keys.Select(LockSystem.LockQuery.GetAvatarPlayer).Where(p => p != null && AboardSystem.IsAboard(p, vesselId))
                .Concat(new[] { news.Pilot }).Distinct().OrderBy(p => p).ToArray();
            return news;
        }

        /// <summary>
        /// Each kerbal, with the launch from which the part around it comes
        /// </summary>
        private static IEnumerable<KeyValuePair<string, uint>> CrewOf(Vessel.Classes.Vessel vessel) => vessel.Parts.GetAllValues().SelectMany(part =>
            part.Fields.GetAll().Where(f => f.Key == "crew" && !string.IsNullOrWhiteSpace(f.Value))
                .Select(f => new KeyValuePair<string, uint>(f.Value, uint.TryParse(part.Fields.GetSingle("mid")?.Value, out var launch) ? launch : 0)));

        private static string Field(Guid vesselId, string field) =>
            VesselStoreSystem.CurrentVessels.TryGetValue(vesselId, out var vessel) ? vessel.Fields.GetSingle(field)?.Value : null;

        private static string BodyOf(Guid vesselId) => VesselStoreSystem.CurrentVessels.TryGetValue(vesselId, out var vessel) ? vessel.GetOrbitingBodyName() : null;
    }
}
