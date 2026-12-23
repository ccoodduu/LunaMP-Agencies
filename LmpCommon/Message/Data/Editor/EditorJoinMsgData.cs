using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Editor
{
    public class EditorJoinMsgData : EditorBaseMsgData
    {
        /// <inheritdoc />
        internal EditorJoinMsgData() { }
        public override EditorMessageType EditorMessageType => EditorMessageType.Join;
        public override string ClassName { get; } = nameof(EditorJoinMsgData);
    }
}
