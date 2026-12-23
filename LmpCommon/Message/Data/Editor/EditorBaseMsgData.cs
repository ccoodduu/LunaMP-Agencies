using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;
using System;

namespace LmpCommon.Message.Data.Editor
{
    public abstract class EditorBaseMsgData : MessageData
    {
        /// <inheritdoc />
        internal EditorBaseMsgData() { }
        public override ushort SubType => (ushort)(int)EditorMessageType;
        public abstract EditorMessageType EditorMessageType { get; }

        /// <summary>The craft that several players build together</summary>
        public Guid CraftId;
        public string PlayerName = string.Empty;

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            GuidUtil.Serialize(CraftId, lidgrenMsg);
            lidgrenMsg.Write(PlayerName);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            CraftId = GuidUtil.Deserialize(lidgrenMsg);
            PlayerName = lidgrenMsg.ReadString();
        }

        internal override int InternalGetMessageSize() => GuidUtil.ByteSize + PlayerName.GetByteCount();
    }
}
