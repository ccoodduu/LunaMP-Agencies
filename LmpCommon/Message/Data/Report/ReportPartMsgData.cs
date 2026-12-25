using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;
using LmpCommon.Report;

namespace LmpCommon.Message.Data.Report
{
    public class ReportPartMsgData : ReportBaseMsgData
    {
        /// <inheritdoc />
        internal ReportPartMsgData() { }
        public override ReportMessageType ReportMessageType => ReportMessageType.Part;

        public int ReportId;

        /// <summary>
        /// Whose part it is, <see cref="ReportInbox.Server"/> for that of the server, which fills this in
        /// </summary>
        public string Owner = string.Empty;

        /// <summary>
        /// <see cref="ReportPartState.Coming"/> for a piece. Otherwise none will come.
        /// </summary>
        public ReportPartState State;

        public int Number;
        public int Count;

        /// <summary>
        /// Empty when the message is broken
        /// </summary>
        public byte[] Piece = new byte[0];

        public override string ClassName { get; } = nameof(ReportPartMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            lidgrenMsg.Write(ReportId);
            lidgrenMsg.Write(Owner);
            lidgrenMsg.Write((byte)State);
            lidgrenMsg.Write(Number);
            lidgrenMsg.Write(Count);
            lidgrenMsg.Write((ushort)Piece.Length);
            lidgrenMsg.Write(Piece);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            ReportId = lidgrenMsg.ReadInt32();
            Owner = lidgrenMsg.ReadString();
            State = (ReportPartState)lidgrenMsg.ReadByte();
            Number = lidgrenMsg.ReadInt32();
            Count = lidgrenMsg.ReadInt32();
            var length = lidgrenMsg.ReadUInt16();
            Piece = length > ReportRules.PieceBytes || length > (lidgrenMsg.LengthBits - lidgrenMsg.Position) / 8 ? new byte[0] : lidgrenMsg.ReadBytes(length);
        }

        internal override int InternalGetMessageSize() =>
            sizeof(int) * 3 + Owner.GetByteCount() + sizeof(byte) + sizeof(ushort) + Piece.Length;
    }
}
