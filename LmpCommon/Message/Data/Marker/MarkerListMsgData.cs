using Lidgren.Network;
using LmpCommon.Markers;
using LmpCommon.Message.Types;
using System.Linq;

namespace LmpCommon.Message.Data.Marker
{
    /// <summary>
    /// All markers that this player may see. They replace those from before.
    /// </summary>
    public class MarkerListMsgData : MarkerBaseMsgData
    {
        /// <inheritdoc />
        internal MarkerListMsgData() { }
        public override MarkerMessageType MarkerMessageType => MarkerMessageType.List;

        public SharedMarker[] Markers = new SharedMarker[0];

        public override string ClassName { get; } = nameof(MarkerListMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            lidgrenMsg.Write(Markers.Length);
            foreach (var marker in Markers) lidgrenMsg.Write(marker);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            Markers = new SharedMarker[lidgrenMsg.ReadInt32()];
            for (var i = 0; i < Markers.Length; i++) Markers[i] = lidgrenMsg.ReadMarker();
        }

        internal override int InternalGetMessageSize() => sizeof(int) + Markers.Sum(m => m.GetByteCount());
    }
}
