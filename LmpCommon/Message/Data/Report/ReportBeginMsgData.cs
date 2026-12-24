using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Report
{
    public class ReportBeginMsgData : ReportBaseMsgData
    {
        /// <inheritdoc />
        internal ReportBeginMsgData() { }
        public override ReportMessageType ReportMessageType => ReportMessageType.Begin;

        /// <summary>
        /// What went wrong, in the words of the player. The server only needs it when the report stays there.
        /// </summary>
        public string Text = string.Empty;

        public override string ClassName { get; } = nameof(ReportBeginMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg) => lidgrenMsg.Write(Text);

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg) => Text = lidgrenMsg.ReadString();

        internal override int InternalGetMessageSize() => Text.GetByteCount();
    }
}
