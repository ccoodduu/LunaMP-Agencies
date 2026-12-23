using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Editor
{
    /// <summary>
    /// The whole craft. From a player: a change of the craft with the given number. From the server: the craft that has this number now.
    /// </summary>
    public class EditorCraftMsgData : EditorBaseMsgData
    {
        /// <inheritdoc />
        internal EditorCraftMsgData() { }
        public override EditorMessageType EditorMessageType => EditorMessageType.Craft;

        public int Number;
        public string CraftName = string.Empty;

        /// <summary>The compressed craft, see <see cref="LmpCommon.Craft.CraftText"/>. The server does not look inside.</summary>
        public byte[] Data = new byte[0];
        public int NumBytes;

        public override string ClassName { get; } = nameof(EditorCraftMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write(Number);
            lidgrenMsg.Write(CraftName);
            lidgrenMsg.Write(NumBytes);
            lidgrenMsg.Write(Data, 0, NumBytes);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            Number = lidgrenMsg.ReadInt32();
            CraftName = lidgrenMsg.ReadString();
            NumBytes = lidgrenMsg.ReadInt32();
            Data = lidgrenMsg.ReadBytes(NumBytes);
        }

        internal override int InternalGetMessageSize() =>
            base.InternalGetMessageSize() + sizeof(int) * 2 + CraftName.GetByteCount() + sizeof(byte) * NumBytes;
    }
}
