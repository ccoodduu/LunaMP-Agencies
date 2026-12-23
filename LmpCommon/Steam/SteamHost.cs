using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace LmpCommon.Steam
{
    /// <summary>
    /// The end of the tunnel in the game of a player who is on a server. It passes the packets of Steam friends to that server and back,
    /// on its own thread, so a loading screen here does not disconnect them.
    /// </summary>
    public sealed class SteamHost : IDisposable
    {
        public const int MaxGuests = 8;

        private readonly ISteamPackets _steam;
        private readonly SteamRules _rules;
        private readonly TimeSpan _silence;
        private readonly Action<string> _log;
        private readonly Dictionary<ulong, Guest> _guests = new Dictionary<ulong, Guest>();
        private readonly byte[] _buffer = new byte[ushort.MaxValue];
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly Thread _thread;
        private volatile bool _stop;
        private volatile int _guestCount;
        private IPEndPoint _server;
        private TimeSpan _nextCheck;

        /// <param name="silence">A guest that sends nothing for so long is gone</param>
        public SteamHost(ISteamPackets steam, SteamRules rules, TimeSpan silence, Action<string> log)
        {
            _steam = steam;
            _rules = rules;
            _silence = silence;
            _log = log;
            _thread = new Thread(Run) { IsBackground = true, Name = "LMP Steam host" };
            _thread.Start();
        }

        public int Guests => _guestCount;

        /// <summary>
        /// Says goodbye and waits until the guests have left the server too.
        /// </summary>
        public void Dispose()
        {
            _stop = true;
            _thread.Join(TunnelSocket.Farewell + TimeSpan.FromSeconds(1));
        }

        private void Run()
        {
            while (!_stop || _guests.Count > 0)
            {
                var busy = false;
                try
                {
                    FollowPlayer();
                    busy = ReceiveFromSteam();
                    foreach (var guest in _guests.Values) busy |= ReceiveFromServer(guest);
                    if (_clock.Elapsed >= _nextCheck)
                    {
                        _nextCheck = _clock.Elapsed + TimeSpan.FromMilliseconds(200);
                        RemoveGone();
                    }
                }
                catch (Exception e)
                {
                    _log($"Steam host: {e}");
                    if (_stop) return;
                    Thread.Sleep(1000);
                }

                _guestCount = _guests.Count;
                if (!busy) Thread.Sleep(_guests.Count == 0 ? 50 : 1);
            }
        }

        /// <summary>
        /// When this player leaves the server, the guests have to leave it too.
        /// </summary>
        private void FollowPlayer()
        {
            var server = _stop ? null : _rules.Server;
            if (Equals(server, _server)) return;

            _server = server;
            foreach (var guest in _guests.Values) SendAway(guest);
        }

        private void SendAway(Guest guest)
        {
            if (guest.LeavesAt != null) return;
            SendTo(guest.Id, TunnelFrame.Bye(guest.Connection));
            guest.LeavesAt = _clock.Elapsed + TunnelSocket.Farewell;
        }

        private bool ReceiveFromSteam()
        {
            for (var i = 0; i < TunnelSocket.PacketsPerTurn; i++)
            {
                if (!_steam.TryReceive(_buffer, TunnelFrame.ToHost, out var length, out var player)) return i > 0;
                if (length < 1) continue;

                _guests.TryGetValue(player, out var guest);
                var connection = TunnelFrame.Connection(_buffer, length);
                if (guest != null && guest.Connection == connection) guest.HeardAt = _clock.Elapsed;
                if ((FrameType)_buffer[0] == FrameType.Hello)
                {
                    Answer(player, guest, connection, TunnelFrame.Detail(_buffer, length));
                    continue;
                }

                if (guest == null || guest.Connection != connection) continue;
                if ((FrameType)_buffer[0] == FrameType.Data)
                {
                    if (guest.Received.TryAdd(_buffer, length, out var packet)) guest.Socket.Send(packet, null);
                }
                else if ((FrameType)_buffer[0] == FrameType.Bye && guest.LeavesAt == null)
                {
                    // The last packets can be behind this one. Without them the server keeps the player's name taken.
                    guest.LeavesAt = _clock.Elapsed + TunnelSocket.Farewell;
                }
            }

            return true;
        }

        private void Answer(ulong player, Guest guest, uint connection, byte version)
        {
            if (_stop || !_rules.MayAsk(player, _steam.IsFriend(player))) return;

            // The guest asks until it hears an answer, and later to show that it is still there.
            if (guest == null || guest.Connection != connection)
            {
                var refusal = version != TunnelFrame.Version ? SteamRefusal.OtherVersion
                    : _server == null ? _rules.Refuses ?? SteamRefusal.NotOnServer
                    : guest == null && _guests.Count >= MaxGuests ? SteamRefusal.Full
                    : (SteamRefusal?)null;
                if (refusal != null)
                {
                    SendTo(player, TunnelFrame.Refused(connection, refusal.Value));
                    return;
                }

                guest?.Socket.Dispose();
                _guests[player] = new Guest(player, connection, TunnelSocket.To(_server)) { HeardAt = _clock.Elapsed };
                _log($"Steam host: a friend joins through this game, {_guests.Count} in all");
            }

            if (_server != null) SendTo(player, TunnelFrame.Welcome(connection, _rules.ServerNumber, _server));
        }

        private bool ReceiveFromServer(Guest guest)
        {
            for (var i = 0; i < TunnelSocket.PacketsPerTurn; i++)
            {
                if (!guest.Socket.TryReceive(_buffer, out var length, out _)) return i > 0;
                guest.Sent.Send(_buffer, length, (frame, size) => _steam.Send(guest.Id, frame, size, false, TunnelFrame.ToGuest));
            }

            return true;
        }

        private void RemoveGone()
        {
            foreach (var guest in _guests.Values.ToArray())
            {
                if (_clock.Elapsed - guest.HeardAt > _silence) SendAway(guest);
                if (guest.LeavesAt == null || _clock.Elapsed < guest.LeavesAt) continue;

                guest.Socket.Dispose();
                _guests.Remove(guest.Id);
                _steam.Close(guest.Id, TunnelFrame.ToGuest);
                _steam.Close(guest.Id, TunnelFrame.ToHost);
                _log($"Steam host: a friend left, {_guests.Count} in all");
            }
        }

        private void SendTo(ulong player, byte[] frame) => _steam.Send(player, frame, frame.Length, true, TunnelFrame.ToGuest);

        private sealed class Guest
        {
            internal readonly ulong Id;
            internal readonly uint Connection;
            internal readonly TunnelSocket Socket;
            internal readonly PacketParts Sent, Received;
            internal TimeSpan HeardAt;
            internal TimeSpan? LeavesAt;

            internal Guest(ulong id, uint connection, TunnelSocket socket)
            {
                Id = id;
                Connection = connection;
                Socket = socket;
                Sent = new PacketParts(connection);
                Received = new PacketParts(connection);
            }
        }
    }
}
