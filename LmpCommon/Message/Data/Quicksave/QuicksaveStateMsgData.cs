using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;
using LmpCommon.Quicksave;
using System;

namespace LmpCommon.Message.Data.Quicksave
{
    /// <summary>
    /// Always the whole state. Only the message with the highest revision counts.
    /// </summary>
    public class QuicksaveStateMsgData : QuicksaveBaseMsgData
    {
        /// <inheritdoc />
        internal QuicksaveStateMsgData() { }
        public override QuicksaveMessageType QuicksaveMessageType => QuicksaveMessageType.State;

        /// <summary>A new object for every message that arrives, so it may be kept</summary>
        public GoBackInfo Info = new GoBackInfo();

        public override string ClassName { get; } = nameof(QuicksaveStateMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            lidgrenMsg.Write(Info.Revision);
            lidgrenMsg.Write((byte)Info.State);
            lidgrenMsg.Write(Info.Id);
            lidgrenMsg.Write(Info.Proposer);
            lidgrenMsg.Write((byte)Info.Notice);
            lidgrenMsg.Write(Info.Point);
            lidgrenMsg.Write(Info.SecondsAgo);
            lidgrenMsg.Write(Info.Launch);
            Warp.SharedClockStateMsgData.WriteNames(lidgrenMsg, Info.Missing);
            Warp.SharedClockStateMsgData.WriteNames(lidgrenMsg, Info.NoticePlayers);
            lidgrenMsg.Write((ushort)Info.Awaited.Length);
            foreach (var vessel in Info.Awaited) GuidUtil.Serialize(vessel, lidgrenMsg);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            Info = new GoBackInfo
            {
                Revision = lidgrenMsg.ReadInt32(),
                State = (GoBackState)lidgrenMsg.ReadByte(),
                Id = lidgrenMsg.ReadInt32(),
                Proposer = lidgrenMsg.ReadString(),
                Notice = (QuicksaveNotice)lidgrenMsg.ReadByte(),
                Point = lidgrenMsg.ReadString(),
                SecondsAgo = lidgrenMsg.ReadDouble(),
                Launch = lidgrenMsg.ReadInt32(),
                Missing = Warp.SharedClockStateMsgData.ReadNames(lidgrenMsg),
                NoticePlayers = Warp.SharedClockStateMsgData.ReadNames(lidgrenMsg),
                Awaited = new Guid[lidgrenMsg.ReadUInt16()]
            };
            for (var i = 0; i < Info.Awaited.Length; i++) Info.Awaited[i] = GuidUtil.Deserialize(lidgrenMsg);
        }

        internal override int InternalGetMessageSize() => sizeof(int) * 3 + sizeof(byte) * 2 + sizeof(double) + sizeof(ushort) * 3 + GuidUtil.ByteSize * Info.Awaited.Length +
            Info.Proposer.GetByteCount() + Info.Point.GetByteCount() +
            Info.Missing.GetByteCount(Info.Missing.Length) + Info.NoticePlayers.GetByteCount(Info.NoticePlayers.Length);
    }
}
