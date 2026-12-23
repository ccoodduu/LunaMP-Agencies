using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Handshake
{
    /// <summary>The mods of a player as the text of an LMPModControl.xml, in which everything that changes parts is mandatory</summary>
    public class HandshakeModsMsgData : HandshakeBaseMsgData
    {
        /// <inheritdoc />
        internal HandshakeModsMsgData() { }
        public override HandshakeMessageType HandshakeMessageType => HandshakeMessageType.Mods;

        public string Mods;

        public override string ClassName { get; } = nameof(HandshakeModsMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write(Mods);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            Mods = lidgrenMsg.ReadString();
        }

        internal override int InternalGetMessageSize() => base.InternalGetMessageSize() + Mods.GetByteCount();
    }
}
