using Lidgren.Network;
using LmpCommon.Markers;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Marker
{
    /// <summary>
    /// A new marker, or a new text for one that exists.
    /// </summary>
    public class MarkerSetMsgData : MarkerBaseMsgData
    {
        /// <inheritdoc />
        internal MarkerSetMsgData() { }
        public override MarkerMessageType MarkerMessageType => MarkerMessageType.Set;

        public SharedMarker Marker = new SharedMarker();

        public override string ClassName { get; } = nameof(MarkerSetMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg) => lidgrenMsg.Write(Marker);
        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg) => Marker = lidgrenMsg.ReadMarker();
        internal override int InternalGetMessageSize() => Marker.GetByteCount();
    }
}
