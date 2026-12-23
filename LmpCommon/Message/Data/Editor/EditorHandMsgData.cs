using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Editor
{
    /// <summary>
    /// From a player: the parts beside the craft, for example in the hand. The server keeps those that were on the craft until they are back or
    /// thrown away.
    /// </summary>
    public class EditorHandMsgData : EditorBaseMsgData
    {
        /// <inheritdoc />
        internal EditorHandMsgData() { }
        public override EditorMessageType EditorMessageType => EditorMessageType.Hand;

        /// <summary>Name and number of each part, as in a craft file</summary>
        public string[] InHand = new string[0];

        public override string ClassName { get; } = nameof(EditorHandMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write((ushort)InHand.Length);
            foreach (var part in InHand) lidgrenMsg.Write(part);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            InHand = new string[lidgrenMsg.ReadUInt16()];
            for (var i = 0; i < InHand.Length; i++) InHand[i] = lidgrenMsg.ReadString();
        }

        internal override int InternalGetMessageSize()
        {
            var size = base.InternalGetMessageSize() + sizeof(ushort);
            foreach (var part in InHand) size += part.GetByteCount();
            return size;
        }
    }
}
