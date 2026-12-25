using Lidgren.Network;
using LmpCommon.Enums;
using LmpCommon.Message.Client.Base;
using LmpCommon.Message.Data.Report;
using LmpCommon.Message.Types;
using System;
using System.Collections.Generic;

namespace LmpCommon.Message.Client
{
    public class ReportCliMsg : CliMsgBase<ReportBaseMsgData>
    {
        /// <inheritdoc />
        internal ReportCliMsg() { }

        /// <inheritdoc />
        public override string ClassName { get; } = nameof(ReportCliMsg);

        /// <inheritdoc />
        protected override Dictionary<ushort, Type> SubTypeDictionary { get; } = new Dictionary<ushort, Type>
        {
            [(ushort)ReportMessageType.Begin] = typeof(ReportBeginMsgData),
            [(ushort)ReportMessageType.Part] = typeof(ReportPartMsgData),
            [(ushort)ReportMessageType.WithoutChat] = typeof(ReportWithoutChatMsgData),
        };

        public override ClientMessageType MessageType => ClientMessageType.Report;
        protected override int DefaultChannel => 30;
        public override NetDeliveryMethod NetDeliveryMethod => NetDeliveryMethod.ReliableOrdered;
    }
}
