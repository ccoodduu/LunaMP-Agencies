using Lidgren.Network;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Aboard;
using LmpCommon.Message.Server.Base;
using LmpCommon.Message.Types;
using System;
using System.Collections.Generic;

namespace LmpCommon.Message.Server
{
    public class AboardSrvMsg : SrvMsgBase<AboardBaseMsgData>
    {
        /// <inheritdoc />
        internal AboardSrvMsg() { }

        /// <inheritdoc />
        public override string ClassName { get; } = nameof(AboardSrvMsg);

        /// <inheritdoc />
        protected override Dictionary<ushort, Type> SubTypeDictionary { get; } = new Dictionary<ushort, Type>
        {
            [(ushort)AboardMessageType.State] = typeof(AboardStateMsgData),
            [(ushort)AboardMessageType.ControlRequest] = typeof(AboardControlRequestMsgData),
            [(ushort)AboardMessageType.ControlAnswer] = typeof(AboardControlAnswerMsgData),
            [(ushort)AboardMessageType.Hatch] = typeof(AboardHatchMsgData),
        };

        public override ServerMessageType MessageType => ServerMessageType.Aboard;
        protected override int DefaultChannel => 24;
        public override NetDeliveryMethod NetDeliveryMethod => Data.SubType == (ushort)AboardMessageType.State ?
            NetDeliveryMethod.UnreliableSequenced : NetDeliveryMethod.ReliableOrdered;
    }
}
