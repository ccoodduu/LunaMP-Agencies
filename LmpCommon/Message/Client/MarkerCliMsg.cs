using Lidgren.Network;
using LmpCommon.Enums;
using LmpCommon.Message.Client.Base;
using LmpCommon.Message.Data.Marker;
using LmpCommon.Message.Types;
using System;
using System.Collections.Generic;

namespace LmpCommon.Message.Client
{
    public class MarkerCliMsg : CliMsgBase<MarkerBaseMsgData>
    {
        /// <inheritdoc />
        internal MarkerCliMsg() { }

        /// <inheritdoc />
        public override string ClassName { get; } = nameof(MarkerCliMsg);

        /// <inheritdoc />
        protected override Dictionary<ushort, Type> SubTypeDictionary { get; } = new Dictionary<ushort, Type>
        {
            [(ushort)MarkerMessageType.Request] = typeof(MarkerRequestMsgData),
            [(ushort)MarkerMessageType.Set] = typeof(MarkerSetMsgData),
            [(ushort)MarkerMessageType.Remove] = typeof(MarkerRemoveMsgData),
        };

        public override ClientMessageType MessageType => ClientMessageType.Marker;
        protected override int DefaultChannel => 28;
        public override NetDeliveryMethod NetDeliveryMethod => NetDeliveryMethod.ReliableOrdered;
    }
}
