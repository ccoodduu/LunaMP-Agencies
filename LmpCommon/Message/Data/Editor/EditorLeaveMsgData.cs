using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Editor
{
    /// <summary>
    /// From the player who leaves, and from the server to those who stay
    /// </summary>
    public class EditorLeaveMsgData : EditorBaseMsgData
    {
        /// <inheritdoc />
        internal EditorLeaveMsgData() { }
        public override EditorMessageType EditorMessageType => EditorMessageType.Leave;

        public bool Launched;

        public override string ClassName { get; } = nameof(EditorLeaveMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write(Launched);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            Launched = lidgrenMsg.ReadBoolean();
        }

        internal override int InternalGetMessageSize() => base.InternalGetMessageSize() + sizeof(bool);
    }
}
