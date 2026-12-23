using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Quicksave
{
    public enum GoBackState { Idle, Proposed, GoingBack }

    public enum QuicksaveNotice { None, Saved, NotSaved, TooSoon, NoQuicksave, Declined, NoAnswer, Withdrawn, NotPossible }

    /// <summary>
    /// What the players know about going back. A higher revision replaces a lower one.
    /// </summary>
    public class GoBackInfo
    {
        /// <summary>
        /// The reason of the disconnection starts with this. The message about going back could get lost just before the connection ends.
        /// </summary>
        public const string Farewell = "The server goes back to ";

        public int Revision;
        public GoBackState State;
        public int Id;
        public string Proposer = "";
        /// <summary>The players who have not answered</summary>
        public string[] Missing = new string[0];
        public QuicksaveNotice Notice;
        /// <summary>The players that the notice is about</summary>
        public string[] NoticePlayers = new string[0];
        /// <summary>The restore point, in words</summary>
        public string Point = "";
        /// <summary>How long ago the point was made, in real seconds</summary>
        public double SecondsAgo;
    }

    /// <summary>
    /// The rules for going back to a quicksave: one player proposes, and all others must accept. All methods take a clock in
    /// seconds and return whether something changed that the players must know.
    /// </summary>
    public class GoBackVote
    {
        public const double AnswerSeconds = 30;

        private readonly Dictionary<string, bool> _accepted = new Dictionary<string, bool>();
        private double _deadline;

        public GoBackState State { get; private set; }
        public int Id { get; private set; }
        public string Proposer { get; private set; } = "";
        public QuicksaveNotice Notice { get; private set; }
        public string[] NoticePlayers { get; private set; } = new string[0];
        public string[] Players => _accepted.Keys.OrderBy(n => n, StringComparer.Ordinal).ToArray();
        public string[] Missing => State != GoBackState.Proposed ? new string[0] :
            _accepted.Where(p => !p.Value).Select(p => p.Key).OrderBy(n => n, StringComparer.Ordinal).ToArray();

        public bool Join(string player)
        {
            if (_accepted.ContainsKey(player)) return false;
            _accepted.Add(player, false);
            return true;
        }

        public bool Leave(string player)
        {
            if (!_accepted.Remove(player)) return false;
            if (State == GoBackState.Proposed && player == Proposer) End(QuicksaveNotice.Withdrawn, player);
            else Count();
            return true;
        }

        /// <summary>A proposal of somebody else counts as an answer to the one that runs.</summary>
        public bool Propose(string player, double clock)
        {
            if (!_accepted.ContainsKey(player) || State == GoBackState.GoingBack) return false;
            if (State == GoBackState.Proposed) return player != Proposer && Accept(player, Id);
            foreach (var other in Players) _accepted[other] = other == player;
            Id++;
            State = GoBackState.Proposed;
            Proposer = player;
            _deadline = clock + AnswerSeconds;
            Tell(QuicksaveNotice.None);
            Count();
            return true;
        }

        public bool Accept(string player, int id)
        {
            if (State != GoBackState.Proposed || id != Id || !_accepted.TryGetValue(player, out var before) || before) return false;
            _accepted[player] = true;
            Count();
            return true;
        }

        public bool Decline(string player, int id)
        {
            if (State != GoBackState.Proposed || id != Id || !_accepted.ContainsKey(player)) return false;
            End(player == Proposer ? QuicksaveNotice.Withdrawn : QuicksaveNotice.Declined, player);
            return true;
        }

        public bool Tick(double clock)
        {
            if (State != GoBackState.Proposed || clock < _deadline) return false;
            End(QuicksaveNotice.NoAnswer, Missing);
            return true;
        }

        /// <summary>The server goes back without asking, or it could not do what everybody wants.</summary>
        public void Set(GoBackState state) => State = state;

        public void Tell(QuicksaveNotice notice, params string[] players)
        {
            Notice = notice;
            NoticePlayers = players;
        }

        private void Count()
        {
            if (State == GoBackState.Proposed && _accepted.Values.All(a => a)) State = GoBackState.GoingBack;
        }

        private void End(QuicksaveNotice notice, params string[] players)
        {
            State = GoBackState.Idle;
            Tell(notice, players);
        }
    }
}
