using System;
using System.Diagnostics;
using System.Net;
using System.Threading;

namespace LmpCommon.Steam
{
    public enum SteamGuestState
    {
        Asking,
        Open,
        Refused,
        NoAnswer,
        FriendLeft
    }

    /// <summary>
    /// The end of the tunnel in the game of a player who joins a Steam friend. LMP connects to <see cref="LocalEndPoint"/> as if it were the
    /// server.
    /// </summary>
    public sealed class SteamGuest : IDisposable
    {
        private static readonly TimeSpan AskAgain = TimeSpan.FromSeconds(1);
        /// <summary>LMP can be silent for a while before it connects, and the friend must not take us for gone.</summary>
        private static readonly TimeSpan StillHere = TimeSpan.FromSeconds(2);

        private readonly ISteamPackets _steam;
        private readonly TimeSpan _patience;
        private readonly Action<string> _log;
        private readonly uint _connection = TunnelFrame.RandomNumber();
        private readonly TunnelSocket _socket = TunnelSocket.OnThisComputer();
        private readonly PacketParts _sent, _received;
        private readonly byte[] _buffer = new byte[ushort.MaxValue];
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly Thread _thread;
        private EndPoint _lmp;
        private TimeSpan _askAt;
        private volatile bool _leave;
        private volatile int _state;
        private volatile int _refusal;
        private volatile IPEndPoint _publicServer;

        /// <param name="patience">How long to wait for an answer. A game that loads a scene cannot answer.</param>
        public SteamGuest(ISteamPackets steam, ulong friend, TimeSpan patience, Action<string> log)
        {
            _steam = steam;
            Friend = friend;
            _patience = patience;
            _log = log;
            _sent = new PacketParts(_connection);
            _received = new PacketParts(_connection);
            LocalEndPoint = _socket.LocalEndPoint;
            _thread = new Thread(Run) { IsBackground = true, Name = "LMP Steam guest" };
            _thread.Start();
        }

        public ulong Friend { get; }
        public IPEndPoint LocalEndPoint { get; }
        public SteamGuestState State => (SteamGuestState)_state;

        /// <summary>Why the friend said no, in the state Refused.</summary>
        public SteamRefusal Refusal => (SteamRefusal)_refusal;

        /// <summary>In the state Open the address of the server on the internet, or null when only the friend can reach it.</summary>
        public IPEndPoint PublicServer => _publicServer;

        /// <summary>In the state Open: another number is another server.</summary>
        public uint ServerNumber { get; private set; }

        /// <summary>Steam knows that the friend cannot be reached.</summary>
        public void Unreachable() => Interlocked.CompareExchange(ref _state, (int)SteamGuestState.NoAnswer, (int)SteamGuestState.Asking);

        /// <summary>
        /// Lets the last packets of LMP through, then ends by itself.
        /// </summary>
        public void Leave() => _leave = true;

        /// <summary>
        /// Leaves and waits for the end.
        /// </summary>
        public void Dispose()
        {
            _leave = true;
            _thread.Join(TunnelSocket.Farewell + TimeSpan.FromSeconds(1));
        }

        private void Run()
        {
            TimeSpan? end = null;
            while (end == null || _clock.Elapsed < end)
            {
                var busy = false;
                try
                {
                    if (_leave && end == null)
                    {
                        SendToFriend(TunnelFrame.Bye(_connection));
                        end = _clock.Elapsed + (State == SteamGuestState.Asking ? TimeSpan.Zero : TunnelSocket.Farewell);
                    }

                    if (State == SteamGuestState.Asking || State == SteamGuestState.Open) Ask();
                    busy = ReceiveFromSteam() | ReceiveFromLmp();
                }
                catch (Exception e)
                {
                    _log($"Steam guest: {e}");
                    if (_leave) break;
                    Thread.Sleep(1000);
                }

                if (!busy) Thread.Sleep(State == SteamGuestState.Open ? 1 : 20);
            }

            _socket.Dispose();
        }

        private void Ask()
        {
            if (State == SteamGuestState.Asking && _clock.Elapsed > _patience)
            {
                Unreachable();
            }
            else if (_clock.Elapsed >= _askAt && !_leave)
            {
                _askAt = _clock.Elapsed + (State == SteamGuestState.Asking ? AskAgain : StillHere);
                SendToFriend(TunnelFrame.Hello(_connection));
            }
        }

        private bool ReceiveFromSteam()
        {
            for (var i = 0; i < TunnelSocket.PacketsPerTurn; i++)
            {
                if (!_steam.TryReceive(_buffer, TunnelFrame.ToGuest, out var length, out var player)) return i > 0;
                if (length < 1 || player != Friend || TunnelFrame.Connection(_buffer, length) != _connection) continue;

                switch ((FrameType)_buffer[0])
                {
                    case FrameType.Data when _lmp != null && _received.TryAdd(_buffer, length, out var packet):
                        _socket.Send(packet, _lmp);
                        break;
                    case FrameType.Welcome when State == SteamGuestState.Asking:
                        ServerNumber = TunnelFrame.ServerNumber(_buffer, length);
                        _publicServer = TunnelFrame.PublicServer(_buffer, length);
                        _state = (int)SteamGuestState.Open;
                        break;
                    case FrameType.Refused when State == SteamGuestState.Asking:
                        _refusal = TunnelFrame.Detail(_buffer, length);
                        _state = (int)SteamGuestState.Refused;
                        break;
                    case FrameType.Bye when State == SteamGuestState.Open:
                        _state = (int)SteamGuestState.FriendLeft;
                        break;
                }
            }

            return true;
        }

        private bool ReceiveFromLmp()
        {
            for (var i = 0; i < TunnelSocket.PacketsPerTurn; i++)
            {
                if (!_socket.TryReceive(_buffer, out var length, out var sender)) return i > 0;
                _lmp = sender;
                // Also after the friend left: the goodbye of LMP still has to reach the server.
                if (State == SteamGuestState.Open || State == SteamGuestState.FriendLeft)
                    _sent.Send(_buffer, length, (frame, size) => _steam.Send(Friend, frame, size, false, TunnelFrame.ToHost));
            }

            return true;
        }

        private void SendToFriend(byte[] frame) => _steam.Send(Friend, frame, frame.Length, true, TunnelFrame.ToHost);
    }
}
