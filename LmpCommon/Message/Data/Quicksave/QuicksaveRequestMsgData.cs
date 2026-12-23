using Lidgren.Network;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Quicksave
{
    public enum QuicksaveAction { Ready, Save, Propose, Accept, Decline }

    public class QuicksaveRequestMsgData : QuicksaveBaseMsgData
    {
        /// <inheritdoc />
        internal QuicksaveRequestMsgData() { }
        public override QuicksaveMessageType QuicksaveMessageType => QuicksaveMessageType.Request;

        public QuicksaveAction Action;
        /// <summary>The proposal that an answer is for</summary>
        public int Id;

        public override string ClassName { get; } = nameof(QuicksaveRequestMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            lidgrenMsg.Write((byte)Action);
            lidgrenMsg.Write(Id);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            Action = (QuicksaveAction)lidgrenMsg.ReadByte();
            Id = lidgrenMsg.ReadInt32();
        }

        internal override int InternalGetMessageSize() => sizeof(byte) + sizeof(int);
    }
}
