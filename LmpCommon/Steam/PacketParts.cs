using System;

namespace LmpCommon.Steam
{
    /// <summary>
    /// LMP sends packets that are larger than Steam carries. This cuts them into frames and puts them together again. A packet with a
    /// lost part is lost. One object for each direction and connection.
    /// </summary>
    internal sealed class PacketParts
    {
        private const int Header = 10;
        private const int PartSize = TunnelFrame.MaxSize - Header;
        private const int MaxParts = 8;
        internal const int MaxPacket = PartSize * MaxParts;
        /// <summary>Packets that can be under way at the same time.</summary>
        private const int Slots = 32;
        /// <summary>Lidgren's question whether larger packets arrive. Each would be more parts, of which one can get lost.</summary>
        private const byte ExpandMtuRequest = 140;

        private readonly uint _connection;
        private readonly byte[] _frame = new byte[TunnelFrame.MaxSize];
        private readonly Slot[] _slots = new Slot[Slots];
        private uint _number;

        internal PacketParts(uint connection) => _connection = connection;

        internal void Send(byte[] packet, int length, Action<byte[], int> send)
        {
            if (length < 1 || length > MaxPacket || packet[0] == ExpandMtuRequest) return;

            var parts = (length + PartSize - 1) / PartSize;
            _frame[0] = (byte)FrameType.Data;
            TunnelFrame.Write(_frame, TunnelFrame.ConnectionAt, _connection);
            TunnelFrame.Write(_frame, 6, _number++);
            for (var part = 0; part < parts; part++)
            {
                var size = Math.Min(PartSize, length - part * PartSize);
                _frame[5] = (byte)(part << 4 | parts);
                Buffer.BlockCopy(packet, part * PartSize, _frame, Header, size);
                send(_frame, Header + size);
            }
        }

        /// <summary>
        /// Answers true when the frame completes a packet. The packet is valid until the next call.
        /// </summary>
        internal bool TryAdd(byte[] frame, int length, out ArraySegment<byte> packet)
        {
            packet = default(ArraySegment<byte>);
            var size = length - Header;
            if (size < 1 || size > PartSize || TunnelFrame.Connection(frame, length) != _connection) return false;

            int part = frame[5] >> 4, parts = frame[5] & 0xF;
            if (part >= parts || parts > MaxParts || part < parts - 1 && size != PartSize) return false;
            if (parts == 1)
            {
                packet = new ArraySegment<byte>(frame, Header, size);
                return true;
            }

            var number = TunnelFrame.Read(frame, 6);
            var slot = _slots[number % Slots] ?? (_slots[number % Slots] = new Slot());
            if (slot.Number != number || slot.Parts != parts) slot.Begin(number, parts);
            if ((slot.Arrived & 1 << part) != 0) return false;

            slot.Arrived |= 1 << part;
            Buffer.BlockCopy(frame, Header, slot.Data, part * PartSize, size);
            if (part == parts - 1) slot.Length = part * PartSize + size;
            if (slot.Arrived != (1 << parts) - 1) return false;

            packet = new ArraySegment<byte>(slot.Data, 0, slot.Length);
            return true;
        }

        private sealed class Slot
        {
            internal readonly byte[] Data = new byte[MaxPacket];
            internal uint Number;
            internal int Parts, Arrived, Length;

            internal void Begin(uint number, int parts)
            {
                Number = number;
                Parts = parts;
                Arrived = Length = 0;
            }
        }
    }
}
