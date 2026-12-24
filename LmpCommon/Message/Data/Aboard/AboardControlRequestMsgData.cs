using Lidgren.Network;
using LmpCommon.Aboard;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Aboard
{
    /// <summary>
    /// The player asks the pilot of the vessel for the controls or for a role.
    /// </summary>
    public class AboardControlRequestMsgData : AboardBaseMsgData
    {
        /// <inheritdoc />
        internal AboardControlRequestMsgData() { }
        public override AboardMessageType AboardMessageType => AboardMessageType.ControlRequest;

        public AboardRole Role;

        public override string ClassName { get; } = nameof(AboardControlRequestMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write((byte)Role);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            Role = (AboardRole)lidgrenMsg.ReadByte();
        }

        internal override int InternalGetMessageSize() => base.InternalGetMessageSize() + sizeof(byte);
    }
}
