using Lidgren.Network;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Report
{
    /// <summary>
    /// The chat is in the log of the server, so one player who does not want it in reports decides for all
    /// </summary>
    public class ReportChatMsgData : ReportBaseMsgData
    {
        /// <inheritdoc />
        internal ReportChatMsgData() { }
        public override ReportMessageType ReportMessageType => ReportMessageType.Chat;

        public bool LeaveOut;

        public override string ClassName { get; } = nameof(ReportChatMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg) => lidgrenMsg.Write(LeaveOut);

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg) => LeaveOut = lidgrenMsg.ReadBoolean();

        internal override int InternalGetMessageSize() => sizeof(byte);
    }
}
