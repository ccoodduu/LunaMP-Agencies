using Lidgren.Network;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Aboard
{
    /// <summary>
    /// A hatch between two parts was opened or closed from the inside.
    /// </summary>
    public class AboardHatchMsgData : AboardBaseMsgData
    {
        /// <inheritdoc />
        internal AboardHatchMsgData() { }
        public override AboardMessageType AboardMessageType => AboardMessageType.Hatch;

        public uint PartFlightId;
        public int Index;
        public bool Open;

        public override string ClassName { get; } = nameof(AboardHatchMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write(PartFlightId);
            lidgrenMsg.Write(Index);
            lidgrenMsg.Write(Open);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            PartFlightId = lidgrenMsg.ReadUInt32();
            Index = lidgrenMsg.ReadInt32();
            Open = lidgrenMsg.ReadBoolean();
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + sizeof(uint) + sizeof(int) + sizeof(bool);
        }
    }
}
