using Lidgren.Network;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Quicksave;
using LmpCommon.Message.Client.Base;
using LmpCommon.Message.Types;
using System;
using System.Collections.Generic;

namespace LmpCommon.Message.Client
{
    public class QuicksaveCliMsg : CliMsgBase<QuicksaveBaseMsgData>
    {
        /// <inheritdoc />
        internal QuicksaveCliMsg() { }

        /// <inheritdoc />
        public override string ClassName { get; } = nameof(QuicksaveCliMsg);

        /// <inheritdoc />
        protected override Dictionary<ushort, Type> SubTypeDictionary { get; } = new Dictionary<ushort, Type>
        {
            [(ushort)QuicksaveMessageType.Request] = typeof(QuicksaveRequestMsgData),
            [(ushort)QuicksaveMessageType.Place] = typeof(QuicksavePlaceMsgData),
        };

        public override ClientMessageType MessageType => ClientMessageType.Quicksave;
        /// <summary>That of the vessels, so a place arrives after the vessels that belong to it</summary>
        protected override int DefaultChannel => 8;

        public override NetDeliveryMethod NetDeliveryMethod => NetDeliveryMethod.ReliableOrdered;
    }
}
