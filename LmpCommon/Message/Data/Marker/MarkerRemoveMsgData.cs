using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;
using System;

namespace LmpCommon.Message.Data.Marker
{
    public class MarkerRemoveMsgData : MarkerBaseMsgData
    {
        /// <inheritdoc />
        internal MarkerRemoveMsgData() { }
        public override MarkerMessageType MarkerMessageType => MarkerMessageType.Remove;

        public Guid MarkerId;

        public override string ClassName { get; } = nameof(MarkerRemoveMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg) => GuidUtil.Serialize(MarkerId, lidgrenMsg);
        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg) => MarkerId = GuidUtil.Deserialize(lidgrenMsg);
        internal override int InternalGetMessageSize() => GuidUtil.ByteSize;
    }
}
