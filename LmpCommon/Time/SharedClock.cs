using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Time
{
    public enum SharedClockState { Idle, Proposed, Warping, Holding }

    public enum SharedClockNotice { None, Declined, NoAnswer, Withdrawn, Stopped, Arrived, Resumed }

    /// <summary>
    /// What the players know about the shared clock. A higher revision replaces a lower one.
    /// </summary>
    public class SharedClockInfo
    {
        public int Revision;
        public SharedClockState State;
        public int Id;
        public string Proposer = "";
        /// <summary>The rate that the proposer asked for</summary>
        public double ProposedRate = 1;
        /// <summary>The warp of KSP that also works in the atmosphere</summary>
        public bool Physics;
        /// <summary>Universal time to stop at, or 0 to go on until somebody stops</summary>
        public double Target;
        /// <summary>The player who keeps the warp at its rate</summary>
        public string Slowest = "";
        public SharedClockNotice Notice;
        /// <summary>The players that the notice is about</summary>
        public string[] NoticePlayers = new string[0];
        /// <summary>The players who have not answered the proposal, or for whom the clock stands still</summary>
        public string[] Missing = new string[0];
        public ClockSegment Segment;
    }

    /// <summary>
    /// The rules of the shared warp: one player proposes, the others accept, and the slowest decides. All methods take the
    /// server clock in seconds and return whether something changed that the players must know.
    /// </summary>
    public class SharedClock
    {
        public const double AnswerSeconds = 30;
        /// <summary>A change must reach all players before it counts</summary>
        public const double LeadSeconds = 0.3;
        /// <summary>A game with many mods needs one minute to join and load a flight</summary>
        public const double HoldSeconds = 120;
        public const double MaxPhysicsRate = 4;

        private class Player
        {
            public double Limit = double.MaxValue;
            public double PhysicsLimit = MaxPhysicsRate;
            public double Wish = double.MaxValue;
            public bool Accepted;
            public double Rate(bool physics) => Math.Max(1, Math.Min(physics ? PhysicsLimit : Limit, Wish));
        }

        private readonly Dictionary<string, Player> _players = new Dictionary<string, Player>();
        private readonly HashSet<string> _away = new HashSet<string>();
        private double _deadline;

        public SharedClock(double difference) => Plan = new ClockPlan(difference);

        public ClockPlan Plan { get; }
        public SharedClockState State { get; private set; }
        public int Id { get; private set; }
        public string Proposer { get; private set; } = "";
        /// <summary>The rate that the proposer asked for</summary>
        public double ProposedRate { get; private set; } = 1;
        /// <summary>The warp of KSP that also works in the atmosphere</summary>
        public bool Physics { get; private set; }
        /// <summary>Universal time to stop at, or 0 to go on until somebody stops</summary>
        public double Target { get; private set; }
        public SharedClockNotice Notice { get; private set; }
        /// <summary>The players that the notice is about</summary>
        public string[] NoticePlayers { get; private set; } = new string[0];

        /// <summary>The players who have not answered the proposal, or for whom the clock stands still</summary>
        public string[] Missing => (State == SharedClockState.Holding ? _away : State != SharedClockState.Proposed ? Enumerable.Empty<string>() :
            _players.Where(p => !p.Value.Accepted).Select(p => p.Key)).OrderBy(n => n, StringComparer.Ordinal).ToArray();

        /// <summary>The player who keeps the warp at its rate</summary>
        public string Slowest => State != SharedClockState.Warping ? "" :
            _players.OrderBy(p => p.Value.Rate(Physics)).ThenBy(p => p.Key, StringComparer.Ordinal).First().Key;

        public SharedClockInfo Describe(int revision) => new SharedClockInfo
        {
            Revision = revision, State = State, Id = Id, Proposer = Proposer, ProposedRate = ProposedRate, Physics = Physics, Target = Target,
            Slowest = Slowest, Notice = Notice, NoticePlayers = NoticePlayers, Missing = Missing, Segment = Plan.Latest
        };

        public bool Join(string player)
        {
            if (_players.ContainsKey(player)) return false;
            _players.Add(player, new Player { Accepted = State == SharedClockState.Warping });
            return true;
        }

        public bool Leave(string player, double clock)
        {
            if (!_players.Remove(player)) return false;
            if (State == SharedClockState.Holding) return true;
            if (_players.Count == 0 || State == SharedClockState.Proposed && player == Proposer) End(SharedClockNotice.Withdrawn, clock, player);
            else Update(clock);
            return true;
        }

        public bool Propose(string player, double rate, double target, double clock, bool physics = false)
        {
            if (State == SharedClockState.Holding || !_players.TryGetValue(player, out var entry) || !(rate > 1) || double.IsInfinity(rate) || double.IsNaN(target)) return false;
            if (target > 0 && target <= Plan.TimeAt(clock)) return false;
            // A warp on rails waits at 1x while somebody is in the air. That one may ask for the other kind meanwhile.
            if (State == SharedClockState.Warping && physics != Physics)
            {
                if (Plan.Latest.Rate > 1) return false;
                State = SharedClockState.Idle;
            }

            if (State == SharedClockState.Warping)
            {
                if (target > 0) Target = target;
                return Wish(player, rate, clock);
            }

            if (State == SharedClockState.Proposed && player != Proposer) return Accept(player, Id, clock);

            if (State == SharedClockState.Idle)
            {
                foreach (var other in _players.Values)
                {
                    other.Wish = double.MaxValue;
                    other.Accepted = false;
                }

                Id++;
                Notice = SharedClockNotice.None;
                NoticePlayers = new string[0];
            }

            State = SharedClockState.Proposed;
            Physics = physics;
            Proposer = player;
            ProposedRate = rate;
            Target = target;
            _deadline = clock + AnswerSeconds;
            entry.Wish = rate;
            entry.Accepted = true;
            Update(clock);
            return true;
        }

        public bool Accept(string player, int id, double clock)
        {
            if (State != SharedClockState.Proposed || id != Id || !_players.TryGetValue(player, out var entry) || entry.Accepted) return false;
            entry.Accepted = true;
            Update(clock);
            return true;
        }

        public bool Decline(string player, int id, double clock)
        {
            if (State != SharedClockState.Proposed || id != Id || !_players.ContainsKey(player)) return false;
            End(player == Proposer ? SharedClockNotice.Withdrawn : SharedClockNotice.Declined, clock, player);
            return true;
        }

        public bool Stop(string player, int id, double clock)
        {
            if (State == SharedClockState.Proposed) return Decline(player, id, clock);
            if (State != SharedClockState.Warping || id != Id || !_players.ContainsKey(player)) return false;
            End(SharedClockNotice.Stopped, clock, player);
            return true;
        }

        /// <summary>The rate that a player wants during a warp. The others may be slower, never faster.</summary>
        public bool Wish(string player, double rate, double clock)
        {
            if (State != SharedClockState.Warping || !(rate >= 1) || !_players.TryGetValue(player, out var entry)) return false;
            entry.Wish = rate;
            return Update(clock);
        }

        /// <summary>The fastest rate that the player's vessel allows. Also counts for the next warp.</summary>
        public bool Limit(string player, double rate, double clock)
        {
            if (!(rate >= 1) || !_players.TryGetValue(player, out var entry)) return false;
            entry.Limit = rate;
            return Update(clock);
        }

        /// <summary>Stops the clock at once at this universal time, until all these players are back.</summary>
        public void Hold(IEnumerable<string> players, double time, double clock)
        {
            _away.UnionWith(players);
            if (_away.Count == 0) return;
            State = SharedClockState.Holding;
            _deadline = clock + HoldSeconds;
            Plan.Add(new ClockSegment { Start = clock, Time = time, Rate = 0 }, clock);
        }

        public bool Back(string player, double clock)
        {
            if (State != SharedClockState.Holding || !_away.Remove(player)) return false;
            if (_away.Count == 0) End(SharedClockNotice.Resumed, clock);
            return true;
        }

        /// <summary>Somebody who is back does not want to wait for the others any more.</summary>
        public bool GoOn(string player, double clock)
        {
            if (State != SharedClockState.Holding || !_players.ContainsKey(player) || _away.Contains(player)) return false;
            End(SharedClockNotice.Resumed, clock, Missing);
            return true;
        }

        /// <summary>The fastest rate at which the player's computer can simulate the vessels.</summary>
        public bool PhysicsLimit(string player, double rate, double clock)
        {
            if (!(rate >= 1) || !_players.TryGetValue(player, out var entry)) return false;
            entry.PhysicsLimit = Math.Min(rate, MaxPhysicsRate);
            return Update(clock);
        }

        public bool Tick(double clock)
        {
            if (State == SharedClockState.Holding && clock >= _deadline)
            {
                End(SharedClockNotice.Resumed, clock, Missing);
                return true;
            }

            if (State == SharedClockState.Proposed && clock >= _deadline)
            {
                End(SharedClockNotice.NoAnswer, clock, Missing);
                return true;
            }

            if (State == SharedClockState.Warping && Target > 0 && Plan.TimeAt(clock) >= Target)
            {
                End(SharedClockNotice.Arrived, clock, Proposer);
                return true;
            }

            return false;
        }

        private bool Update(double clock)
        {
            if (State == SharedClockState.Proposed && _players.Values.All(p => p.Accepted)) State = SharedClockState.Warping;
            return State == SharedClockState.Warping && Run(_players.Values.Min(p => p.Rate(Physics)), clock);
        }

        private void End(SharedClockNotice notice, double clock, params string[] players)
        {
            State = SharedClockState.Idle;
            _away.Clear();
            Target = 0;
            Notice = notice;
            NoticePlayers = players;
            Run(1, clock);
        }

        private bool Run(double rate, double clock)
        {
            var physics = Physics && rate > 1;
            if (rate == Plan.Latest.Rate && Target == Plan.Latest.Target && physics == Plan.Latest.Physics) return false;
            var start = Math.Max(clock + LeadSeconds, Plan.Latest.Start);
            Plan.Add(new ClockSegment { Start = start, Time = Plan.TimeAt(start), Rate = rate, Target = Target, Physics = physics }, clock);
            return true;
        }
    }
}
