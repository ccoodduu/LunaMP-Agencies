using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;
using System;

namespace LmpCommon.Message.Data.Aboard
{
    public abstract class AboardBaseMsgData : MessageData
    {
        /// <inheritdoc />
        internal AboardBaseMsgData() { }
        public override ushort SubType => (ushort)(int)AboardMessageType;
        public abstract AboardMessageType AboardMessageType { get; }

        public Guid VesselId;
        public string PlayerName = string.Empty;

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            GuidUtil.Serialize(VesselId, lidgrenMsg);
            lidgrenMsg.Write(PlayerName);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            VesselId = GuidUtil.Deserialize(lidgrenMsg);
            PlayerName = lidgrenMsg.ReadString();
        }

        internal override int InternalGetMessageSize()
        {
            return GuidUtil.ByteSize + PlayerName.GetByteCount();
        }
    }
}
