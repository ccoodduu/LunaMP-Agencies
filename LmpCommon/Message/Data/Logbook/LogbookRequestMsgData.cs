using Lidgren.Network;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Logbook
{
    /// <summary>
    /// The game runs. The server answers with the goals and the log.
    /// </summary>
    public class LogbookRequestMsgData : LogbookBaseMsgData
    {
        /// <inheritdoc />
        internal LogbookRequestMsgData() { }
        public override LogbookMessageType LogbookMessageType => LogbookMessageType.Request;

        public override string ClassName { get; } = nameof(LogbookRequestMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg) { }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg) { }

        internal override int InternalGetMessageSize() => 0;
    }
}
