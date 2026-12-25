using Lidgren.Network;
using LmpCommon.Enums;
using LmpCommon.Message.Server.Base;
using LmpCommon.Message.Data.Logbook;
using LmpCommon.Message.Types;
using System;
using System.Collections.Generic;

namespace LmpCommon.Message.Server
{
    public class LogbookSrvMsg : SrvMsgBase<LogbookBaseMsgData>
    {
        /// <inheritdoc />
        internal LogbookSrvMsg() { }

        /// <inheritdoc />
        public override string ClassName { get; } = nameof(LogbookSrvMsg);

        /// <inheritdoc />
        protected override Dictionary<ushort, Type> SubTypeDictionary { get; } = new Dictionary<ushort, Type>
        {
            [(ushort)LogbookMessageType.Goals] = typeof(LogbookGoalsMsgData),
            [(ushort)LogbookMessageType.Entries] = typeof(LogbookEntriesMsgData),
            [(ushort)LogbookMessageType.Missions] = typeof(LogbookMissionsMsgData),
        };

        public override ServerMessageType MessageType => ServerMessageType.Logbook;
        protected override int DefaultChannel => 27;
        public override NetDeliveryMethod NetDeliveryMethod => NetDeliveryMethod.ReliableOrdered;
    }
}
