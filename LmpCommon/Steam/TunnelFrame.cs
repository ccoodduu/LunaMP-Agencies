using System;
using System.Net;
using System.Net.Sockets;

namespace LmpCommon.Steam
{
    internal enum FrameType : byte
    {
        Hello = 1,
        Welcome = 2,
        Refused = 3,
        Data = 4,
        Bye = 5
    }

    /// <summary>
    /// What the two games say to each other over Steam, see docs/design/steam.md. Each frame has the number that the guest chose for this
    /// connection, so nothing of an earlier one is taken for this one.
    /// </summary>
    public static class TunnelFrame
    {
        /// <summary>The most that Steam carries in one unreliable packet.</summary>
        public const int MaxSize = 1200;

        internal const byte Version = 1;
        /// <summary>Two channels, because a player can bring one friend and ask another.</summary>
        internal const int ToHost = 11, ToGuest = 12;
        internal const int ConnectionAt = 1;
        private const int BodyAt = ConnectionAt + 4, AddressAt = BodyAt + 4;

        internal static byte[] Hello(uint connection) => Frame(FrameType.Hello, connection, Version);

        internal static byte[] Refused(uint connection, SteamRefusal reason) => Frame(FrameType.Refused, connection, (byte)reason);

        internal static byte[] Bye(uint connection) => Frame(FrameType.Bye, connection);

        /// <param name="server">Told to the friend when it is on the internet, so that they can connect to it directly</param>
        /// <param name="number">See <see cref="SteamRules.ServerNumber"/></param>
        internal static byte[] Welcome(uint connection, uint number, IPEndPoint server)
        {
            var address = Unmapped(server.Address);
            var bytes = IsPublic(address) ? address.GetAddressBytes() : new byte[0];
            var body = new byte[4 + bytes.Length + 2];
            Write(body, 0, number);
            bytes.CopyTo(body, 4);
            body[body.Length - 2] = (byte)server.Port;
            body[body.Length - 1] = (byte)(server.Port >> 8);
            return Frame(FrameType.Welcome, connection, body);
        }

        internal static uint ServerNumber(byte[] frame, int length) => length < AddressAt ? 0 : Read(frame, BodyAt);

        internal static uint Connection(byte[] frame, int length) => length < BodyAt ? 0 : Read(frame, ConnectionAt);

        /// <summary>The version in Hello or the reason in Refused.</summary>
        internal static byte Detail(byte[] frame, int length) => length > BodyAt ? frame[BodyAt] : (byte)0;

        /// <summary>
        /// The server's address in Welcome, or null.
        /// </summary>
        internal static IPEndPoint PublicServer(byte[] frame, int length)
        {
            var size = length - AddressAt - 2;
            if (size != 4 && size != 16) return null;

            var address = new byte[size];
            Buffer.BlockCopy(frame, AddressAt, address, 0, size);
            var server = new IPEndPoint(Unmapped(new IPAddress(address)), frame[length - 2] | frame[length - 1] << 8);
            return server.Port != 0 && IsPublic(server.Address) ? server : null;
        }

        /// <summary>
        /// Lidgren writes an IPv4 address as ::ffff:1.2.3.4 when it listens on both.
        /// </summary>
        public static IPAddress Unmapped(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

        internal static bool IsPublic(IPAddress address)
        {
            var bytes = address.GetAddressBytes();
            if (address.AddressFamily == AddressFamily.InterNetworkV6)
                return !address.IsIPv4MappedToIPv6 && (bytes[0] & 0xE0) == 0x20 && !address.IsIPv6Teredo;

            return !(bytes[0] == 0 || bytes[0] == 10 || bytes[0] == 127 || bytes[0] >= 224
                || bytes[0] == 100 && (bytes[1] & 0xC0) == 64
                || bytes[0] == 169 && bytes[1] == 254
                || bytes[0] == 172 && (bytes[1] & 0xF0) == 16
                || bytes[0] == 192 && bytes[1] == 168);
        }

        internal static uint RandomNumber() => Read(Guid.NewGuid().ToByteArray(), 0) | 1;

        internal static uint Read(byte[] frame, int at) => (uint)(frame[at] | frame[at + 1] << 8 | frame[at + 2] << 16 | frame[at + 3] << 24);

        internal static void Write(byte[] frame, int at, uint value)
        {
            for (var i = 0; i < 4; i++) frame[at + i] = (byte)(value >> 8 * i);
        }

        private static byte[] Frame(FrameType type, uint connection, params byte[] body)
        {
            var frame = new byte[BodyAt + body.Length];
            frame[0] = (byte)type;
            Write(frame, ConnectionAt, connection);
            body.CopyTo(frame, BodyAt);
            return frame;
        }
    }
}
