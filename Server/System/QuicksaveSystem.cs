using LmpCommon.Locks;
using LmpCommon.Message.Data.Quicksave;
using LmpCommon.Message.Server;
using LmpCommon.Quicksave;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.RestorePoints;
using Server.Server;
using Server.Settings.Structures;
using Server.System.Vessel;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Server.System
{
    /// <summary>
    /// The common quicksave: any player saves, and all go back together when everybody agrees. See docs/design/restore-points.md.
    /// </summary>
    public static class QuicksaveSystem
    {
        private static readonly TimeSpan BetweenSaves = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan PatienceForPlaces = TimeSpan.FromSeconds(3);
        /// <summary>A launch costs funds and crew as soon as the game has loaded the flight, and the save must be before that.</summary>
        private static readonly TimeSpan PatienceAtLaunch = TimeSpan.FromSeconds(1);
        /// <summary>Who comes back later than this wants to play something else.</summary>
        private static readonly TimeSpan PlacesAreGoodFor = TimeSpan.FromMinutes(10);

        private static readonly object VoteLock = new object();
        private static readonly GoBackVote Vote = new GoBackVote();
        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static int _revision;
        private static RestorePoint _point;
        private static int _launch;

        /// <summary>What the games answered, for each time that they were asked and nobody has saved yet.</summary>
        private static readonly ConcurrentDictionary<int, ConcurrentDictionary<string, (PlayerPlace Place, double Time)>> Captures =
            new ConcurrentDictionary<int, ConcurrentDictionary<string, (PlayerPlace, double)>>();
        private static int _captureId;
        private static TimeSpan _lastSave = -BetweenSaves;

        private static readonly ConcurrentDictionary<string, PlayerPlace> PlacesToReturnTo = new ConcurrentDictionary<string, PlayerPlace>();
        private static Guid[] _awaited = Array.Empty<Guid>();

        /// <summary>Everybody who has the game loaded</summary>
        public static string[] Players { get { lock (VoteLock) return Vote.Players; } }

        /// <summary>Who comes along when the server goes back: also those whose game is still loading since the last time.</summary>
        public static string[] PlayersToBringBack => Players.Union(Clock.Elapsed < PlacesAreGoodFor ? PlacesToReturnTo.Keys : Array.Empty<string>()).ToArray();

        public static void HandleRequest(ClientStructure client, QuicksaveRequestMsgData request)
        {
            var player = client.PlayerName;
            switch (request.Action)
            {
                case QuicksaveAction.Ready:
                    lock (VoteLock)
                    {
                        // The others must see that they wait for one more answer.
                        var changesVote = Vote.Join(player) && Vote.State == GoBackState.Proposed;
                        Publish(changesVote ? null : client);
                    }
                    if (Clock.Elapsed < PlacesAreGoodFor && PlacesToReturnTo.TryRemove(player, out var place)) SendPlace(client, place);
                    break;
                case QuicksaveAction.Save:
                    _ = Task.Run(() => SaveAsync(client));
                    break;
                case QuicksaveAction.Propose:
                    Propose(client, RestorePointSystem.All().FirstOrDefault(p => p.IsQuicksave), QuicksaveNotice.NoQuicksave);
                    break;
                case QuicksaveAction.Launch when GameplaySettings.SettingsStore.CanRevert:
                    var (launch, craft) = (request.Id, request.Craft); // The message goes back into its pool
                    LaunchesUnderWay.Announce(player);
                    _ = Task.Run(() => SaveLaunchAsync(player, launch, craft));
                    break;
                case QuicksaveAction.Revert when GameplaySettings.SettingsStore.CanRevert:
                    Propose(client, RestorePointSystem.BeforeLaunch(player, request.Id), QuicksaveNotice.NoLaunch);
                    break;
                case QuicksaveAction.Accept:
                    Change(() => Vote.Accept(player, request.Id));
                    break;
                case QuicksaveAction.Decline:
                    Change(() => Vote.Decline(player, request.Id));
                    break;
            }
        }

        public static void Leave(ClientStructure client)
        {
            LaunchesUnderWay.Forget(client.PlayerName);
            Change(() =>
            {
                if (!Vote.Leave(client.PlayerName)) return false;
                LastPlayed.Now(client.PlayerName);
                return true;
            });
        }

        public static async Task RunAsync(CancellationToken token)
        {
            while (ServerContext.ServerRunning)
            {
                Change(() => Vote.Tick(Clock.Elapsed.TotalSeconds));
                try
                {
                    await Task.Delay(500, token);
                }
                catch (TaskCanceledException)
                {
                    break;
                }
            }
        }

        /// <summary>The first thing after going back: the clock stands still until these players are where they were.</summary>
        public static void WaitFor(IReadOnlyCollection<string> players, IReadOnlyDictionary<string, PlayerPlace> places, double time)
        {
            foreach (var player in players) PlacesToReturnTo[player] = places.TryGetValue(player, out var place) ? place : new PlayerPlace();
            _awaited = PlacesToReturnTo.Values.Where(p => p.Scene == PlaceScene.Flight).Select(p => p.VesselId).Distinct().ToArray();
            SharedClockSystem.Hold(players, time);
        }

        /// <summary>From now on the games know that the connection ends to go back, and join again by themselves.</summary>
        public static void AnnounceGoingBack(RestorePoint point)
        {
            lock (VoteLock)
            {
                SetPoint(point);
                Vote.Set(GoBackState.GoingBack);
            }

            Publish();
        }

        #region Saving

        public static void HandlePlace(ClientStructure client, QuicksavePlaceMsgData message)
        {
            if (Captures.TryGetValue(message.Id, out var capture)) capture[client.PlayerName] = (message.Place, message.Time);
        }

        /// <summary>
        /// The server only knows where a vessel was up to some seconds ago, and not at all where the players are. So the games tell it.
        /// </summary>
        /// <param name="launching">The player whose launch this is for. There is no time to wait for games that load a flight.</param>
        private static async Task<PointInfo> AskGamesAsync(string madeBy, TimeSpan patience, string launching = null)
        {
            LaunchesUnderWay.Wait(launching);
            var id = Interlocked.Increment(ref _captureId);
            var captured = Captures[id] = new ConcurrentDictionary<string, (PlayerPlace Place, double Time)>();
            var message = ServerContext.ServerMessageFactory.CreateNewMessageData<QuicksaveCaptureMsgData>();
            message.Id = id;
            MessageQueuer.SendToAllClients<QuicksaveSrvMsg>(message);
            var asked = Stopwatch.StartNew();
            string[] Missing() => Players.Where(p => !captured.ContainsKey(p) && !(launching != null && LaunchesUnderWay.IsLoading(p))).ToArray();
            while (asked.Elapsed < patience && (Missing().Length > 0 || VesselDataUpdater.IsBusy)) await Task.Delay(20);
            Captures.TryRemove(id, out _);
            if (Missing().Length > 0) LunaLog.Debug($"The save does not know where {string.Join(", ", Missing())} was");

            var places = captured.ToDictionary(c => c.Key, c => c.Value.Place);
            // Who is still on the way back from the last time will be on that way again.
            foreach (var player in PlayersToBringBack)
                if (!places.ContainsKey(player) && (PlacesToReturnTo.TryGetValue(player, out var place) || (place = PlaceByLocks(player)) != null)) places[player] = place;
            // Saving takes a moment. The clock has to go back to when the vessels were where they are in the save.
            var now = TimeSystem.UniversalTime;
            var taken = captured.Values.Select(c => c.Time).Where(t => Math.Abs(t - now) < RestorePointSystem.MaxSecondsOff).DefaultIfEmpty(now).Max();
            return new PointInfo { MadeBy = madeBy, UniversalTime = taken, Places = places };
        }

        /// <summary>Where a player flies whose game is too slow to answer, or null</summary>
        private static PlayerPlace PlaceByLocks(string player)
        {
            var locks = LockSystem.LockQuery.GetAllPlayerLocks(player).ToArray();
            var control = locks.FirstOrDefault(l => l.Type == LockType.Control);
            return control == null ? null : new PlayerPlace
            {
                Scene = PlaceScene.Flight, VesselId = control.VesselId, Flies = true, Kerbal = locks.FirstOrDefault(l => l.Type == LockType.Avatar)?.KerbalName ?? ""
            };
        }

        /// <summary>For a revert. Nobody waits for it, and nobody hears of it.</summary>
        private static async Task SaveLaunchAsync(string player, int launch, string craft)
        {
            try
            {
                // After a revert the same launch comes once more, and the old point is still right.
                if (RestorePointSystem.BeforeLaunch(player, launch) != null) return;
                var about = await AskGamesAsync(player, PatienceAtLaunch, player);
                about.Launch = launch;
                RestorePointSystem.Save(RestorePoint.LaunchOf(craft, player), about: about, launching: player);
            }
            catch (Exception e)
            {
                LunaLog.Error($"Error while saving before a launch: {e}");
            }
        }

        private static async Task SaveAsync(ClientStructure client)
        {
            try
            {
                lock (VoteLock)
                {
                    if (Vote.State == GoBackState.GoingBack) return;
                    if (Clock.Elapsed - _lastSave < BetweenSaves)
                    {
                        Vote.Tell(QuicksaveNotice.TooSoon);
                        Publish(client);
                        return;
                    }

                    _lastSave = Clock.Elapsed;
                }

                var about = await AskGamesAsync(client.PlayerName, PatienceForPlaces);
                var saved = RestorePointSystem.Save(RestorePoint.Quicksave + client.PlayerName, about: about);
                lock (VoteLock) Vote.Tell(saved != null ? QuicksaveNotice.Saved : QuicksaveNotice.NotSaved, client.PlayerName);
                Publish();
            }
            catch (Exception e)
            {
                LunaLog.Error($"Error during a quicksave: {e}");
            }
        }

        #endregion

        #region Going back

        /// <param name="missing">What to tell when there is no point</param>
        private static void Propose(ClientStructure client, RestorePoint point, QuicksaveNotice missing)
        {
            void Refuse(QuicksaveNotice why, params string[] players)
            {
                lock (VoteLock)
                {
                    Vote.Tell(why, players);
                    Publish(client);
                }
            }

            if (point == null || !Supervisor.IsPresent)
            {
                Refuse(point == null ? missing : QuicksaveNotice.NotPossible);
                return;
            }

            // They cannot be asked, and nobody may throw away what they did.
            var away = RestorePointSystem.PlayedSince(point).Except(Players).ToArray();
            if (away.Length > 0)
            {
                Refuse(QuicksaveNotice.SomebodyAway, away);
                return;
            }

            lock (VoteLock)
            {
                // Two players with F9 mean the same, but a launch is something else.
                if (Vote.State == GoBackState.Proposed && _point.File != point.File && (_point.IsLaunch || point.IsLaunch))
                {
                    Refuse(QuicksaveNotice.OtherQuestion);
                    return;
                }

                Change(() =>
                {
                    // The one that the others are asked about must not change while they think.
                    if (Vote.State == GoBackState.Idle) SetPoint(point);
                    return Vote.Propose(client.PlayerName, Clock.Elapsed.TotalSeconds);
                });
            }
        }

        private static void SetPoint(RestorePoint point)
        {
            _point = point;
            _launch = point.IsLaunch ? RestorePointSystem.LaunchNumber(point) : 0;
        }

        /// <summary>Tells everybody what has changed, and goes back when all have accepted.</summary>
        private static void Change(Func<bool> change)
        {
            GoBackState before, now;
            lock (VoteLock)
            {
                before = Vote.State;
                if (!change()) return;
                now = Vote.State;
                if (before != now) LunaLog.Debug($"Going back: {before} to {now}, asked by {Vote.Proposer}, {Vote.Notice} {string.Join(", ", Vote.NoticePlayers)}");
                Publish();
            }

            if (before != now && now == GoBackState.GoingBack) _ = Task.Run(GoBack);
        }

        private static void GoBack()
        {
            if (RestorePointSystem.GoBack(_point, _point.IsLaunch ? RestorePoint.BeforeReverting : RestorePoint.BeforeGoingBack)) return;
            lock (VoteLock)
            {
                Vote.Set(GoBackState.Idle);
                Vote.Tell(QuicksaveNotice.NotPossible);
            }

            Publish();
        }

        #endregion

        private static void SendPlace(ClientStructure client, PlayerPlace place)
        {
            var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<QuicksavePlaceMsgData>();
            msgData.Place = place;
            MessageQueuer.SendToClient<QuicksaveSrvMsg>(client, msgData);
        }

        private static void Publish(ClientStructure onlyTo = null)
        {
            lock (VoteLock)
            {
                var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<QuicksaveStateMsgData>();
                msgData.Info = new GoBackInfo
                {
                    Revision = ++_revision, State = Vote.State, Id = Vote.Id, Proposer = Vote.Proposer, Missing = Vote.Missing, Notice = Vote.Notice,
                    NoticePlayers = Vote.NoticePlayers, Point = _point?.Label ?? "", SecondsAgo = _point == null ? 0 : RestorePointSystem.Age(_point).TotalSeconds, Launch = _launch, Awaited = _awaited
                };
                if (onlyTo != null) MessageQueuer.SendToClient<QuicksaveSrvMsg>(onlyTo, msgData);
                else MessageQueuer.SendToAllClients<QuicksaveSrvMsg>(msgData);
                // It is news only once. Later it would be told again with something else.
                Vote.Tell(QuicksaveNotice.None);
            }
        }
    }
}
