using Lidgren.Network;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Voice;
using LmpCommon.Message.Server.Base;
using LmpCommon.Message.Types;
using System;
using System.Collections.Generic;

namespace LmpCommon.Message.Server
{
    public class VoiceSrvMsg : SrvMsgBase<VoiceBaseMsgData>
    {
        /// <inheritdoc />
        internal VoiceSrvMsg() { }

        /// <inheritdoc />
        public override string ClassName { get; } = nameof(VoiceSrvMsg);

        /// <inheritdoc />
        protected override Dictionary<ushort, Type> SubTypeDictionary { get; } = new Dictionary<ushort, Type>
        {
            [(ushort)VoiceMessageType.Sound] = typeof(VoiceSoundMsgData),
        };

        public override ServerMessageType MessageType => ServerMessageType.Voice;
        protected override int DefaultChannel => 0;
        public override NetDeliveryMethod NetDeliveryMethod => NetDeliveryMethod.Unreliable;
    }
}
