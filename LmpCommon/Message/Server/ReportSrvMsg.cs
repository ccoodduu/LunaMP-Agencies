using Lidgren.Network;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Report;
using LmpCommon.Message.Server.Base;
using LmpCommon.Message.Types;
using System;
using System.Collections.Generic;

namespace LmpCommon.Message.Server
{
    public class ReportSrvMsg : SrvMsgBase<ReportBaseMsgData>
    {
        /// <inheritdoc />
        internal ReportSrvMsg() { }

        /// <inheritdoc />
        public override string ClassName { get; } = nameof(ReportSrvMsg);

        /// <inheritdoc />
        protected override Dictionary<ushort, Type> SubTypeDictionary { get; } = new Dictionary<ushort, Type>
        {
            [(ushort)ReportMessageType.Refused] = typeof(ReportRefusedMsgData),
            [(ushort)ReportMessageType.Request] = typeof(ReportRequestMsgData),
            [(ushort)ReportMessageType.Part] = typeof(ReportPartMsgData),
            [(ushort)ReportMessageType.Stored] = typeof(ReportStoredMsgData),
        };

        public override ServerMessageType MessageType => ServerMessageType.Report;
        protected override int DefaultChannel => 30;
        public override NetDeliveryMethod NetDeliveryMethod => NetDeliveryMethod.ReliableOrdered;
    }
}
