using LmpCommon.Message.Data.Quicksave;
using LmpCommon.Message.Server;
using LmpCommon.Quicksave;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.RestorePoints;
using Server.Server;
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
        /// <summary>Long enough for the message to reach every game before</summary>
        private const double SecondsUntilCapture = 0.5;
        private const double MaxSecondsOff = 10;
        /// <summary>Who comes back later than this wants to play something else.</summary>
        private static readonly TimeSpan PlacesAreGoodFor = TimeSpan.FromMinutes(10);

        private static readonly object VoteLock = new object();
        private static readonly GoBackVote Vote = new GoBackVote();
        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static int _revision;
        private static RestorePoint _point;

        private static readonly ConcurrentDictionary<string, (PlayerPlace Place, double Time)> Captured = new ConcurrentDictionary<string, (PlayerPlace, double)>();
        private static int _captureId;
        private static TimeSpan _lastSave = -BetweenSaves;

        private static readonly ConcurrentDictionary<string, PlayerPlace> PlacesToReturnTo = new ConcurrentDictionary<string, PlayerPlace>();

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
                    Propose(client);
                    break;
                case QuicksaveAction.Accept:
                    Change(() => Vote.Accept(player, request.Id));
                    break;
                case QuicksaveAction.Decline:
                    Change(() => Vote.Decline(player, request.Id));
                    break;
            }
        }

        public static void Leave(ClientStructure client) => Change(() =>
        {
            if (!Vote.Leave(client.PlayerName)) return false;
            LastPlayed.Now(client.PlayerName);
            return true;
        });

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
            SharedClockSystem.Hold(players, time);
        }

        /// <summary>From now on the games know that the connection ends to go back, and join again by themselves.</summary>
        public static void AnnounceGoingBack(RestorePoint point)
        {
            lock (VoteLock)
            {
                _point = point;
                Vote.Set(GoBackState.GoingBack);
            }

            Publish();
        }

        #region Saving

        public static void HandlePlace(ClientStructure client, QuicksavePlaceMsgData message)
        {
            if (message.Id == _captureId) Captured[client.PlayerName] = (message.Place, message.Time);
        }

        /// <summary>
        /// The server only knows where a vessel was up to some seconds ago, and not at all where the players are. So the games tell it.
        /// </summary>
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
                    Captured.Clear();
                    _captureId++;
                }

                var capture = ServerContext.ServerMessageFactory.CreateNewMessageData<QuicksaveCaptureMsgData>();
                capture.Id = _captureId;
                capture.Time = TimeSystem.UniversalTime + SecondsUntilCapture;
                MessageQueuer.SendToAllClients<QuicksaveSrvMsg>(capture);
                var asked = Stopwatch.StartNew();
                while (asked.Elapsed < PatienceForPlaces && (Players.Any(p => !Captured.ContainsKey(p)) || VesselDataUpdater.IsBusy))
                    await Task.Delay(20);

                var missing = Players.Where(p => !Captured.ContainsKey(p)).ToArray();
                if (missing.Length > 0) LunaLog.Debug($"The quicksave does not know where {string.Join(", ", missing)} was");
                // Saving takes a moment. The clock has to go back to when the vessels were where they are in the save.
                var taken = Captured.Values.Select(c => c.Time).Where(t => Math.Abs(t - TimeSystem.UniversalTime) < MaxSecondsOff).DefaultIfEmpty(TimeSystem.UniversalTime).Max();
                var saved = RestorePointSystem.Save(RestorePoint.Quicksave + client.PlayerName, madeBy: client.PlayerName, time: taken,
                    places: Captured.ToDictionary(c => c.Key, c => c.Value.Place));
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

        private static void Propose(ClientStructure client)
        {
            var newest = RestorePointSystem.All().FirstOrDefault(p => p.IsQuicksave);
            var possible = newest == null ? QuicksaveNotice.NoQuicksave : Supervisor.IsPresent ? QuicksaveNotice.None : QuicksaveNotice.NotPossible;
            if (possible != QuicksaveNotice.None)
            {
                lock (VoteLock) Vote.Tell(possible);
                Publish(client);
                return;
            }

            // They cannot be asked, and nobody may throw away what they did.
            var away = RestorePointSystem.PlayedSince(newest).Except(Players).ToArray();
            if (away.Length > 0)
            {
                lock (VoteLock) Vote.Tell(QuicksaveNotice.SomebodyAway, away);
                Publish(client);
                return;
            }

            Change(() =>
            {
                // The one that the others are asked about must not change while they think.
                if (Vote.State == GoBackState.Idle) _point = newest;
                return Vote.Propose(client.PlayerName, Clock.Elapsed.TotalSeconds);
            });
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
            if (RestorePointSystem.GoBack(_point)) return;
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
                    NoticePlayers = Vote.NoticePlayers, Point = _point?.Label ?? "", SecondsAgo = _point == null ? 0 : (DateTime.Now - _point.Time).TotalSeconds
                };
                if (onlyTo != null) MessageQueuer.SendToClient<QuicksaveSrvMsg>(onlyTo, msgData);
                else MessageQueuer.SendToAllClients<QuicksaveSrvMsg>(msgData);
                // It is news only once. Later it would be told again with something else.
                Vote.Tell(QuicksaveNotice.None);
            }
        }
    }
}
