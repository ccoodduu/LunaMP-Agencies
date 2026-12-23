using System;
using System.Collections.Generic;
using System.Net;

namespace LmpCommon.Steam
{
    /// <summary>
    /// Whom a player lets join through the own game.
    /// </summary>
    public enum SteamGuests
    {
        Friends,
        Invited,
        Nobody
    }

    public enum SteamRefusal : byte
    {
        NotOnServer,
        /// <summary>The host of the server lets nobody but themselves bring friends.</summary>
        OnlyThroughHost,
        /// <summary>This player came through a friend too, and a chain would break with each of them.</summary>
        IsGuest,
        OtherVersion,
        Full
    }

    /// <summary>
    /// Who may join through this player's game. The player decides who may ask, the server's host decides whether players can bring friends.
    /// Used from the main thread and the thread of <see cref="SteamHost"/>.
    /// </summary>
    public sealed class SteamRules
    {
        private readonly object _lock = new object();
        private readonly HashSet<ulong> _invited = new HashSet<ulong>();
        private SteamGuests _guests;
        private readonly Func<IPAddress, bool> _isThisComputer;
        private IPEndPoint _server;
        private bool _serverIsHere;
        private readonly Dictionary<IPEndPoint, uint> _numbers = new Dictionary<IPEndPoint, uint>();
        private SteamRefusal? _refuses = SteamRefusal.NotOnServer;

        public SteamRules(Func<IPAddress, bool> isThisComputer = null) => _isThisComputer = isThisComputer ?? LunaNetUtils.IsThisComputer;

        public SteamGuests Guests
        {
            get { lock (_lock) return _guests; }
            set { lock (_lock) _guests = value; }
        }

        /// <summary>Why nobody can join now, or null.</summary>
        public SteamRefusal? Refuses
        {
            get { lock (_lock) return _refuses; }
        }

        /// <summary>The server that friends are brought to, or null while nobody can join.</summary>
        public IPEndPoint Server
        {
            get { lock (_lock) return _refuses == null ? _server : null; }
        }

        /// <summary>
        /// Tells the servers of this player apart, without saying where they are. A friend's game keeps the password for one server only.
        /// </summary>
        public uint ServerNumber
        {
            get { lock (_lock) return _server == null ? 0 : _numbers[_server]; }
        }

        /// <summary>Whether Steam shows friends that they can join.</summary>
        public bool ShowsJoin
        {
            get { lock (_lock) return _guests == SteamGuests.Friends && _refuses == null; }
        }

        public bool CanInvite
        {
            get { lock (_lock) return _guests != SteamGuests.Nobody && _refuses == null; }
        }

        /// <param name="server">Where this player plays, or null</param>
        /// <param name="isGuest">Whether this player came through a friend. Then the server only seems to be on this computer.</param>
        /// <param name="onlyThroughHost">The setting of the server</param>
        public void Plays(IPEndPoint server, bool isGuest, bool onlyThroughHost)
        {
            lock (_lock)
            {
                if (!Equals(server, _server)) _serverIsHere = server != null && _isThisComputer(server.Address);
                _server = server;
                if (server != null && !_numbers.ContainsKey(server)) _numbers[server] = TunnelFrame.RandomNumber();
                _refuses = server == null ? SteamRefusal.NotOnServer
                    : isGuest ? SteamRefusal.IsGuest
                    : onlyThroughHost && !_serverIsHere ? SteamRefusal.OnlyThroughHost
                    : (SteamRefusal?)null;
            }
        }

        public void Invite(ulong friend)
        {
            lock (_lock) _invited.Add(friend);
        }

        /// <summary>
        /// Others get no answer, as if this game was not running.
        /// </summary>
        public bool MayAsk(ulong player, bool isFriend)
        {
            lock (_lock) return isFriend && (_guests == SteamGuests.Friends || _guests == SteamGuests.Invited && _invited.Contains(player));
        }
    }
}
