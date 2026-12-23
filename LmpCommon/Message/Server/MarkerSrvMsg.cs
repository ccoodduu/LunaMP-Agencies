using Lidgren.Network;
using LmpCommon.Enums;
using LmpCommon.Message.Server.Base;
using LmpCommon.Message.Data.Marker;
using LmpCommon.Message.Types;
using System;
using System.Collections.Generic;

namespace LmpCommon.Message.Server
{
    public class MarkerSrvMsg : SrvMsgBase<MarkerBaseMsgData>
    {
        /// <inheritdoc />
        internal MarkerSrvMsg() { }

        /// <inheritdoc />
        public override string ClassName { get; } = nameof(MarkerSrvMsg);

        /// <inheritdoc />
        protected override Dictionary<ushort, Type> SubTypeDictionary { get; } = new Dictionary<ushort, Type>
        {
            [(ushort)MarkerMessageType.List] = typeof(MarkerListMsgData),
            [(ushort)MarkerMessageType.Refused] = typeof(MarkerRefusedMsgData),
        };

        public override ServerMessageType MessageType => ServerMessageType.Marker;
        protected override int DefaultChannel => 28;
        public override NetDeliveryMethod NetDeliveryMethod => NetDeliveryMethod.ReliableOrdered;
    }
}
