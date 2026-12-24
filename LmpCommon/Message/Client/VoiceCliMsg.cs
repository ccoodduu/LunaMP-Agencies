using Lidgren.Network;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Voice;
using LmpCommon.Message.Client.Base;
using LmpCommon.Message.Types;
using System;
using System.Collections.Generic;

namespace LmpCommon.Message.Client
{
    public class VoiceCliMsg : CliMsgBase<VoiceBaseMsgData>
    {
        /// <inheritdoc />
        internal VoiceCliMsg() { }

        /// <inheritdoc />
        public override string ClassName { get; } = nameof(VoiceCliMsg);

        /// <inheritdoc />
        protected override Dictionary<ushort, Type> SubTypeDictionary { get; } = new Dictionary<ushort, Type>
        {
            [(ushort)VoiceMessageType.State] = typeof(VoiceStateMsgData),
            [(ushort)VoiceMessageType.Sound] = typeof(VoiceSoundMsgData),
        };

        public override ClientMessageType MessageType => ClientMessageType.Voice;
        protected override int DefaultChannel => 29;

        /// <summary>
        /// Nothing else in LMP is sent plainly unreliable, so sound neither waits for other messages nor do they wait for it.
        /// </summary>
        public override NetDeliveryMethod NetDeliveryMethod => Data is VoiceSoundMsgData ? NetDeliveryMethod.Unreliable : NetDeliveryMethod.ReliableOrdered;
    }
}
