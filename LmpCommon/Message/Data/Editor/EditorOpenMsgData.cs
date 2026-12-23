using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Editor
{
    /// <summary>
    /// A player lets others build along
    /// </summary>
    public class EditorOpenMsgData : EditorCraftMsgData
    {
        /// <inheritdoc />
        internal EditorOpenMsgData() { }
        public override EditorMessageType EditorMessageType => EditorMessageType.Open;

        /// <summary>The SPH, otherwise the VAB</summary>
        public bool Sph;

        public override string ClassName { get; } = nameof(EditorOpenMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write(Sph);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            Sph = lidgrenMsg.ReadBoolean();
        }

        internal override int InternalGetMessageSize() => base.InternalGetMessageSize() + sizeof(bool);
    }
}
