using Lidgren.Network;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Voice
{
    /// <summary>
    /// A player turns voice on or off. Until then the server takes the player for somebody without voice.
    /// </summary>
    public class VoiceStateMsgData : VoiceBaseMsgData
    {
        /// <inheritdoc />
        internal VoiceStateMsgData() { }
        public override VoiceMessageType VoiceMessageType => VoiceMessageType.State;

        public bool TakesPart;

        /// <summary>
        /// The player hears nobody else. Whether nobody else hears the player is in each <see cref="VoiceSoundMsgData"/>.
        /// </summary>
        public bool OnlyMyAgency;

        public override string ClassName { get; } = nameof(VoiceStateMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            lidgrenMsg.Write(TakesPart);
            lidgrenMsg.Write(OnlyMyAgency);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            TakesPart = lidgrenMsg.ReadBoolean();
            OnlyMyAgency = lidgrenMsg.ReadBoolean();
        }

        internal override int InternalGetMessageSize() => sizeof(byte);
    }
}
