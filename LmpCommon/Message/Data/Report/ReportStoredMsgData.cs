using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Report
{
    public class ReportStoredMsgData : ReportBaseMsgData
    {
        /// <inheritdoc />
        internal ReportStoredMsgData() { }
        public override ReportMessageType ReportMessageType => ReportMessageType.Stored;

        public int ReportId;

        /// <summary>
        /// In the folder of the server. Empty when it could not be written.
        /// </summary>
        public string File = string.Empty;

        public override string ClassName { get; } = nameof(ReportStoredMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            lidgrenMsg.Write(ReportId);
            lidgrenMsg.Write(File);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            ReportId = lidgrenMsg.ReadInt32();
            File = lidgrenMsg.ReadString();
        }

        internal override int InternalGetMessageSize() => sizeof(int) + File.GetByteCount();
    }
}
