using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Editor
{
    /// <summary>
    /// The whole craft. From a player: a change of the craft with the given number. From the server: the craft that has this number now.
    /// </summary>
    public class EditorCraftMsgData : EditorHandMsgData
    {
        /// <inheritdoc />
        internal EditorCraftMsgData() { }
        public override EditorMessageType EditorMessageType => EditorMessageType.Craft;

        public int Number;

        /// <summary>The compressed craft, see <see cref="LmpCommon.Craft.CraftText"/></summary>
        public byte[] Data = new byte[0];
        public int NumBytes;

        public override string ClassName { get; } = nameof(EditorCraftMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write(Number);
            lidgrenMsg.Write(NumBytes);
            lidgrenMsg.Write(Data, 0, NumBytes);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            Number = lidgrenMsg.ReadInt32();
            NumBytes = lidgrenMsg.ReadInt32();
            Data = lidgrenMsg.ReadBytes(NumBytes);
        }

        internal override int InternalGetMessageSize() =>
            base.InternalGetMessageSize() + sizeof(int) * 2 + sizeof(byte) * NumBytes;
    }
}
