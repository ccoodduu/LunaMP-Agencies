using Lidgren.Network;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Report
{
    /// <summary>
    /// The chat is in the log of the server, so one player who does not want it in reports decides for all. It counts until the server ends, because
    /// the log has the chat until then.
    /// </summary>
    public class ReportWithoutChatMsgData : ReportBaseMsgData
    {
        /// <inheritdoc />
        internal ReportWithoutChatMsgData() { }
        public override ReportMessageType ReportMessageType => ReportMessageType.WithoutChat;

        public override string ClassName { get; } = nameof(ReportWithoutChatMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
        }

        internal override int InternalGetMessageSize() => 0;
    }
}
