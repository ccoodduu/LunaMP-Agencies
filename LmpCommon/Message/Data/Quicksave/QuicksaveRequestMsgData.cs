using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Quicksave
{
    public enum QuicksaveAction { Ready, Save, Propose, Accept, Decline, Launch, Revert }

    public class QuicksaveRequestMsgData : QuicksaveBaseMsgData
    {
        /// <inheritdoc />
        internal QuicksaveRequestMsgData() { }
        public override QuicksaveMessageType QuicksaveMessageType => QuicksaveMessageType.Request;

        public QuicksaveAction Action;
        /// <summary>The proposal that an answer is for, or the number that the game gave to a launch</summary>
        public int Id;
        /// <summary>What is launched</summary>
        public string Craft = "";

        public override string ClassName { get; } = nameof(QuicksaveRequestMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            lidgrenMsg.Write((byte)Action);
            lidgrenMsg.Write(Id);
            lidgrenMsg.Write(Craft);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            Action = (QuicksaveAction)lidgrenMsg.ReadByte();
            Id = lidgrenMsg.ReadInt32();
            Craft = lidgrenMsg.ReadString();
        }

        internal override int InternalGetMessageSize() => sizeof(byte) + sizeof(int) + Craft.GetByteCount();
    }
}
