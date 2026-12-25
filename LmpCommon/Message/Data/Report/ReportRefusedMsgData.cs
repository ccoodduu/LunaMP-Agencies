using Lidgren.Network;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Report
{
    /// <summary>
    /// Another report is being made, or one was made a moment ago
    /// </summary>
    public class ReportRefusedMsgData : ReportBaseMsgData
    {
        /// <inheritdoc />
        internal ReportRefusedMsgData() { }
        public override ReportMessageType ReportMessageType => ReportMessageType.Refused;

        /// <summary>
        /// Until the server takes one again. Zero while one is being made: nobody knows how long that takes.
        /// </summary>
        public int Seconds;

        public override string ClassName { get; } = nameof(ReportRefusedMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg) => lidgrenMsg.Write(Seconds);

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg) => Seconds = lidgrenMsg.ReadInt32();

        internal override int InternalGetMessageSize() => sizeof(int);
    }
}
