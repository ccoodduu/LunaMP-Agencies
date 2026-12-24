using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Marker
{
    public abstract class MarkerBaseMsgData : MessageData
    {
        /// <inheritdoc />
        internal MarkerBaseMsgData() { }
        public override ushort SubType => (ushort)(int)MarkerMessageType;
        public abstract MarkerMessageType MarkerMessageType { get; }
    }
}
