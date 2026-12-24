using Lidgren.Network;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Marker
{
    /// <summary>
    /// The game runs and wants the list.
    /// </summary>
    public class MarkerRequestMsgData : MarkerBaseMsgData
    {
        /// <inheritdoc />
        internal MarkerRequestMsgData() { }
        public override MarkerMessageType MarkerMessageType => MarkerMessageType.Request;
        public override string ClassName { get; } = nameof(MarkerRequestMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg) { }
        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg) { }
        internal override int InternalGetMessageSize() => 0;
    }
}
