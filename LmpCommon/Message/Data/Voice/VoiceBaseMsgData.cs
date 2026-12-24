using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Voice
{
    public abstract class VoiceBaseMsgData : MessageData
    {
        /// <inheritdoc />
        internal VoiceBaseMsgData() { }
        public override ushort SubType => (ushort)(int)VoiceMessageType;
        public abstract VoiceMessageType VoiceMessageType { get; }
    }
}
