using Lidgren.Network;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Aboard;
using LmpCommon.Message.Client.Base;
using LmpCommon.Message.Types;
using System;
using System.Collections.Generic;

namespace LmpCommon.Message.Client
{
    public class AboardCliMsg : CliMsgBase<AboardBaseMsgData>
    {
        /// <inheritdoc />
        internal AboardCliMsg() { }

        /// <inheritdoc />
        public override string ClassName { get; } = nameof(AboardCliMsg);

        /// <inheritdoc />
        protected override Dictionary<ushort, Type> SubTypeDictionary { get; } = new Dictionary<ushort, Type>
        {
            [(ushort)AboardMessageType.State] = typeof(AboardStateMsgData),
            [(ushort)AboardMessageType.ControlRequest] = typeof(AboardControlRequestMsgData),
            [(ushort)AboardMessageType.ControlAnswer] = typeof(AboardControlAnswerMsgData),
            [(ushort)AboardMessageType.Hatch] = typeof(AboardHatchMsgData),
        };

        public override ClientMessageType MessageType => ClientMessageType.Aboard;
        protected override int DefaultChannel => 24;
        public override NetDeliveryMethod NetDeliveryMethod => Data.SubType == (ushort)AboardMessageType.State ?
            NetDeliveryMethod.UnreliableSequenced : NetDeliveryMethod.ReliableOrdered;
    }
}
