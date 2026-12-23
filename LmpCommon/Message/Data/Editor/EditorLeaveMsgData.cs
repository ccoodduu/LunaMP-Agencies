using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Editor
{
    /// <summary>
    /// From the player who leaves, and from the server to those who stay. With the own name: the server did not accept a change.
    /// </summary>
    public class EditorLeaveMsgData : EditorBaseMsgData
    {
        /// <inheritdoc />
        internal EditorLeaveMsgData() { }
        public override EditorMessageType EditorMessageType => EditorMessageType.Leave;

        public bool Launched;

        /// <summary>From the server: the names of the parts that this player had in the hand and that have no place on the craft any longer</summary>
        public string[] LostParts = new string[0];

        public override string ClassName { get; } = nameof(EditorLeaveMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write(Launched);
            lidgrenMsg.Write((ushort)LostParts.Length);
            foreach (var part in LostParts) lidgrenMsg.Write(part);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            Launched = lidgrenMsg.ReadBoolean();
            LostParts = new string[lidgrenMsg.ReadUInt16()];
            for (var i = 0; i < LostParts.Length; i++) LostParts[i] = lidgrenMsg.ReadString();
        }

        internal override int InternalGetMessageSize()
        {
            var size = base.InternalGetMessageSize() + sizeof(bool) + sizeof(ushort);
            foreach (var part in LostParts) size += part.GetByteCount();
            return size;
        }
    }
}
