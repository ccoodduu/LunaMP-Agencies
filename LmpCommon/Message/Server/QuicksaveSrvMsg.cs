using Lidgren.Network;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Quicksave;
using LmpCommon.Message.Server.Base;
using LmpCommon.Message.Types;
using System;
using System.Collections.Generic;

namespace LmpCommon.Message.Server
{
    public class QuicksaveSrvMsg : SrvMsgBase<QuicksaveBaseMsgData>
    {
        /// <inheritdoc />
        internal QuicksaveSrvMsg() { }

        /// <inheritdoc />
        public override string ClassName { get; } = nameof(QuicksaveSrvMsg);

        /// <inheritdoc />
        protected override Dictionary<ushort, Type> SubTypeDictionary { get; } = new Dictionary<ushort, Type>
        {
            [(ushort)QuicksaveMessageType.Place] = typeof(QuicksavePlaceMsgData),
            [(ushort)QuicksaveMessageType.Capture] = typeof(QuicksaveCaptureMsgData),
            [(ushort)QuicksaveMessageType.State] = typeof(QuicksaveStateMsgData),
        };

        public override ServerMessageType MessageType => ServerMessageType.Quicksave;
        /// <summary>That of the vessels, so a place arrives after the vessels that belong to it</summary>
        protected override int DefaultChannel => 8;

        public override NetDeliveryMethod NetDeliveryMethod => NetDeliveryMethod.ReliableOrdered;
    }
}
