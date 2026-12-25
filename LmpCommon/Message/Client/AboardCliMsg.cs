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
            [(ushort)AboardMessageType.Prop] = typeof(AboardPropMsgData),
            [(ushort)AboardMessageType.Order] = typeof(AboardOrderMsgData),
            [(ushort)AboardMessageType.Ride] = typeof(AboardRideMsgData),
        };

        public override ClientMessageType MessageType => ClientMessageType.Aboard;
        protected override int DefaultChannel => 24;

        /// <summary>
        /// Only a place is repeated. That a player left is said once.
        /// </summary>
        public override NetDeliveryMethod NetDeliveryMethod => Data is AboardStateMsgData state && state.VesselId != Guid.Empty ?
            NetDeliveryMethod.UnreliableSequenced : NetDeliveryMethod.ReliableOrdered;
    }
}
