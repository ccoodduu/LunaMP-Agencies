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

        public int Revision;
        public SharedClockState State;
        public int Id;
        public string Proposer = "";
        public double ProposedRate;
        public double Target;
        public string Slowest = "";
        public SharedClockNotice Notice;
        public string[] NoticePlayers = new string[0];
        public string[] Missing = new string[0];
        public ClockSegment Segment;

        public override string ClassName { get; } = nameof(SharedClockStateMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);

            lidgrenMsg.Write(Revision);
            lidgrenMsg.Write((byte)State);
            lidgrenMsg.Write(Id);
            lidgrenMsg.Write(Proposer);
            lidgrenMsg.Write(ProposedRate);
            lidgrenMsg.Write(Target);
            lidgrenMsg.Write(Slowest);
            lidgrenMsg.Write((byte)Notice);
            WriteNames(lidgrenMsg, NoticePlayers);
            WriteNames(lidgrenMsg, Missing);
            lidgrenMsg.Write(Segment.Start);
            lidgrenMsg.Write(Segment.Time);
            lidgrenMsg.Write(Segment.Rate);
            lidgrenMsg.Write(Segment.Target);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);

            Revision = lidgrenMsg.ReadInt32();
            State = (SharedClockState)lidgrenMsg.ReadByte();
            Id = lidgrenMsg.ReadInt32();
            Proposer = lidgrenMsg.ReadString();
            ProposedRate = lidgrenMsg.ReadDouble();
            Target = lidgrenMsg.ReadDouble();
            Slowest = lidgrenMsg.ReadString();
            Notice = (SharedClockNotice)lidgrenMsg.ReadByte();
            NoticePlayers = ReadNames(lidgrenMsg);
            Missing = ReadNames(lidgrenMsg);
            Segment = new ClockSegment
            {
                Start = lidgrenMsg.ReadDouble(),
                Time = lidgrenMsg.ReadDouble(),
                Rate = lidgrenMsg.ReadDouble(),
                Target = lidgrenMsg.ReadDouble()
            };
        }

        internal override int InternalGetMessageSize() =>
            base.InternalGetMessageSize() + sizeof(byte) * 2 + sizeof(int) * 2 + sizeof(ushort) * 2 + sizeof(double) * 6 +
            Proposer.GetByteCount() + Slowest.GetByteCount() +
            NoticePlayers.GetByteCount(NoticePlayers.Length) + Missing.GetByteCount(Missing.Length);

        private static void WriteNames(NetOutgoingMessage lidgrenMsg, string[] names)
        {
            lidgrenMsg.Write((ushort)names.Length);
            foreach (var name in names) lidgrenMsg.Write(name);
        }

        private static string[] ReadNames(NetIncomingMessage lidgrenMsg)
        {
            var names = new string[lidgrenMsg.ReadUInt16()];
            for (var i = 0; i < names.Length; i++) names[i] = lidgrenMsg.ReadString();
            return names;
        }
    }
}
