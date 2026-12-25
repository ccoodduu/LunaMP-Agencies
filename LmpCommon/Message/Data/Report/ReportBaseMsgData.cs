using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Report
{
    public abstract class ReportBaseMsgData : MessageData
    {
        /// <inheritdoc />
        internal ReportBaseMsgData() { }
        public override ushort SubType => (ushort)(int)ReportMessageType;
        public abstract ReportMessageType ReportMessageType { get; }
    }
}
