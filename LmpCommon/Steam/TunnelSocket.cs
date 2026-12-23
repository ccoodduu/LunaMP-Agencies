using System;
using System.Net;
using System.Net.Sockets;

namespace LmpCommon.Steam
{
    /// <summary>
    /// A UDP socket that treats every error as a lost packet. LMP itself notices when the other side is gone.
    /// </summary>
    internal sealed class TunnelSocket : IDisposable
    {
        /// <summary>One busy connection must not hold up the others.</summary>
        internal const int PacketsPerTurn = 200;

        /// <summary>How long packets still pass after a goodbye.</summary>
        internal static readonly TimeSpan Farewell = TimeSpan.FromSeconds(1);

        private readonly Socket _socket;

        private TunnelSocket(AddressFamily family)
        {
            _socket = new Socket(family, SocketType.Dgram, ProtocolType.Udp) { Blocking = false, ReceiveBufferSize = 500000, SendBufferSize = 500000 };
            try
            {
                const int windowsReportsClosedPorts = unchecked((int)0x9800000C);
                _socket.IOControl(windowsReportsClosedPorts, new byte[4], null);
            }
            catch (Exception)
            {
                // Only Windows has it.
            }
        }

        internal IPEndPoint LocalEndPoint => (IPEndPoint)_socket.LocalEndPoint;

        /// <summary>
        /// Takes packets from this computer only.
        /// </summary>
        internal static TunnelSocket OnThisComputer()
        {
            var socket = new TunnelSocket(AddressFamily.InterNetwork);
            socket._socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            return socket;
        }

        /// <summary>
        /// Takes packets from the server only.
        /// </summary>
        internal static TunnelSocket To(IPEndPoint server)
        {
            var address = TunnelFrame.Unmapped(server.Address);
            var socket = new TunnelSocket(address.AddressFamily);
            socket._socket.Connect(new IPEndPoint(address, server.Port));
            return socket;
        }

        internal bool TryReceive(byte[] buffer, out int length, out EndPoint sender)
        {
            sender = new IPEndPoint(_socket.AddressFamily == AddressFamily.InterNetwork ? IPAddress.Any : IPAddress.IPv6Any, 0);
            length = 0;
            try
            {
                if (!_socket.Poll(0, SelectMode.SelectRead)) return false;
                length = _socket.ReceiveFrom(buffer, ref sender);
                return true;
            }
            catch (SocketException)
            {
                return false;
            }
        }

        /// <param name="receiver">Or null for a connected socket</param>
        internal void Send(ArraySegment<byte> packet, EndPoint receiver)
        {
            try
            {
                if (receiver == null) _socket.Send(packet.Array, packet.Offset, packet.Count, SocketFlags.None);
                else _socket.SendTo(packet.Array, packet.Offset, packet.Count, SocketFlags.None, receiver);
            }
            catch (SocketException)
            {
            }
        }

        public void Dispose() => _socket.Close();
    }
}
