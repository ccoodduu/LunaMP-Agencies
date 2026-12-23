using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Logbook
{
    public abstract class LogbookBaseMsgData : MessageData
    {
        /// <inheritdoc />
        internal LogbookBaseMsgData() { }
        public override ushort SubType => (ushort)(int)LogbookMessageType;
        public abstract LogbookMessageType LogbookMessageType { get; }
    }
}
