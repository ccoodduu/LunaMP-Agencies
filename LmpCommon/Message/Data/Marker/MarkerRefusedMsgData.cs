using Lidgren.Network;
using LmpCommon.Markers;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Marker
{
    /// <summary>
    /// Only to the player whose marker was not set or changed
    /// </summary>
    public class MarkerRefusedMsgData : MarkerBaseMsgData
    {
        /// <inheritdoc />
        internal MarkerRefusedMsgData() { }
        public override MarkerMessageType MarkerMessageType => MarkerMessageType.Refused;

        public MarkerRefusal Reason;

        public override string ClassName { get; } = nameof(MarkerRefusedMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg) => lidgrenMsg.Write((byte)Reason);
        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg) => Reason = (MarkerRefusal)lidgrenMsg.ReadByte();
        internal override int InternalGetMessageSize() => sizeof(byte);
    }
}
