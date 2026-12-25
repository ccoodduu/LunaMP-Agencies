using Lidgren.Network;
using LmpCommon.Enums;
using LmpCommon.Message.Client.Base;
using LmpCommon.Message.Data.Logbook;
using LmpCommon.Message.Types;
using System;
using System.Collections.Generic;

namespace LmpCommon.Message.Client
{
    public class LogbookCliMsg : CliMsgBase<LogbookBaseMsgData>
    {
        /// <inheritdoc />
        internal LogbookCliMsg() { }

        /// <inheritdoc />
        public override string ClassName { get; } = nameof(LogbookCliMsg);

        /// <inheritdoc />
        protected override Dictionary<ushort, Type> SubTypeDictionary { get; } = new Dictionary<ushort, Type>
        {
            [(ushort)LogbookMessageType.Request] = typeof(LogbookRequestMsgData),
            [(ushort)LogbookMessageType.GoalChange] = typeof(LogbookGoalChangeMsgData),
            [(ushort)LogbookMessageType.MissionTick] = typeof(LogbookMissionTickMsgData),
        };

        public override ClientMessageType MessageType => ClientMessageType.Logbook;
        protected override int DefaultChannel => 27;
        public override NetDeliveryMethod NetDeliveryMethod => NetDeliveryMethod.ReliableOrdered;
    }
}
