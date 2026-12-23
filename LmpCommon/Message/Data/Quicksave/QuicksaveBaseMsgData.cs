using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Quicksave
{
    public abstract class QuicksaveBaseMsgData : MessageData
    {
        /// <inheritdoc />
        internal QuicksaveBaseMsgData() { }
        public override ushort SubType => (ushort)(int)QuicksaveMessageType;
        public abstract QuicksaveMessageType QuicksaveMessageType { get; }
    }
}
