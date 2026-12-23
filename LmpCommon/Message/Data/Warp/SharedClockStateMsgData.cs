using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;
using LmpCommon.Time;

namespace LmpCommon.Message.Data.Warp
{
    /// <summary>
    /// Always the whole state of the shared clock. Only the message with the highest revision counts.
    /// </summary>
    public class SharedClockStateMsgData : WarpBaseMsgData
    {
        /// <inheritdoc />
        internal SharedClockStateMsgData() { }
        public override WarpMessageType WarpMessageType => WarpMessageType.SharedClockState;

        /// <summary>A new object for every message that arrives, so it may be kept</summary>
        public SharedClockInfo Info = new SharedClockInfo();

        public override string ClassName { get; } = nameof(SharedClockStateMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);

            lidgrenMsg.Write(Info.Revision);
            lidgrenMsg.Write((byte)Info.State);
            lidgrenMsg.Write(Info.Id);
            lidgrenMsg.Write(Info.Proposer);
            lidgrenMsg.Write(Info.ProposedRate);
            lidgrenMsg.Write(Info.Target);
            lidgrenMsg.Write(Info.Slowest);
            lidgrenMsg.Write((byte)Info.Notice);
            WriteNames(lidgrenMsg, Info.NoticePlayers);
            WriteNames(lidgrenMsg, Info.Missing);
            lidgrenMsg.Write(Info.Segment.Start);
            lidgrenMsg.Write(Info.Segment.Time);
            lidgrenMsg.Write(Info.Segment.Rate);
            lidgrenMsg.Write(Info.Segment.Target);
            lidgrenMsg.Write(Info.Segment.Physics);
            lidgrenMsg.Write(Info.Physics);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);

            Info = new SharedClockInfo();
            Info.Revision = lidgrenMsg.ReadInt32();
            Info.State = (SharedClockState)lidgrenMsg.ReadByte();
            Info.Id = lidgrenMsg.ReadInt32();
            Info.Proposer = lidgrenMsg.ReadString();
            Info.ProposedRate = lidgrenMsg.ReadDouble();
            Info.Target = lidgrenMsg.ReadDouble();
            Info.Slowest = lidgrenMsg.ReadString();
            Info.Notice = (SharedClockNotice)lidgrenMsg.ReadByte();
            Info.NoticePlayers = ReadNames(lidgrenMsg);
            Info.Missing = ReadNames(lidgrenMsg);
            Info.Segment = new ClockSegment
            {
                Start = lidgrenMsg.ReadDouble(),
                Time = lidgrenMsg.ReadDouble(),
                Rate = lidgrenMsg.ReadDouble(),
                Target = lidgrenMsg.ReadDouble(),
                Physics = lidgrenMsg.ReadBoolean()
            };
            Info.Physics = lidgrenMsg.ReadBoolean();
        }

        internal override int InternalGetMessageSize() =>
            base.InternalGetMessageSize() + sizeof(byte) * 3 + sizeof(int) * 2 + sizeof(ushort) * 2 + sizeof(double) * 6 +
            Info.Proposer.GetByteCount() + Info.Slowest.GetByteCount() +
            Info.NoticePlayers.GetByteCount(Info.NoticePlayers.Length) + Info.Missing.GetByteCount(Info.Missing.Length);

        internal static void WriteNames(NetOutgoingMessage lidgrenMsg, string[] names)
        {
            lidgrenMsg.Write((ushort)names.Length);
            foreach (var name in names) lidgrenMsg.Write(name);
        }

        internal static string[] ReadNames(NetIncomingMessage lidgrenMsg)
        {
            var names = new string[lidgrenMsg.ReadUInt16()];
            for (var i = 0; i < names.Length; i++) names[i] = lidgrenMsg.ReadString();
            return names;
        }
    }
}
