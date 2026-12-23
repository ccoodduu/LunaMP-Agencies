using Lidgren.Network;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Editor;
using LmpCommon.Message.Server.Base;
using LmpCommon.Message.Types;
using System;
using System.Collections.Generic;

namespace LmpCommon.Message.Server
{
    public class EditorSrvMsg : SrvMsgBase<EditorBaseMsgData>
    {
        /// <inheritdoc />
        internal EditorSrvMsg() { }

        /// <inheritdoc />
        public override string ClassName { get; } = nameof(EditorSrvMsg);

        /// <inheritdoc />
        protected override Dictionary<ushort, Type> SubTypeDictionary { get; } = new Dictionary<ushort, Type>
        {
            [(ushort)EditorMessageType.List] = typeof(EditorListMsgData),
            [(ushort)EditorMessageType.Open] = typeof(EditorOpenMsgData),
            [(ushort)EditorMessageType.Join] = typeof(EditorJoinMsgData),
            [(ushort)EditorMessageType.Leave] = typeof(EditorLeaveMsgData),
            [(ushort)EditorMessageType.Craft] = typeof(EditorCraftMsgData),
            [(ushort)EditorMessageType.Hand] = typeof(EditorHandMsgData),
        };

        public override ServerMessageType MessageType => ServerMessageType.Editor;
        protected override int DefaultChannel => 28;
        public override NetDeliveryMethod NetDeliveryMethod => NetDeliveryMethod.ReliableOrdered;
    }
}
