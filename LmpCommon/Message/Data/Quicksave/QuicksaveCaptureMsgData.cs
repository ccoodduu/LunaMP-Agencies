using Lidgren.Network;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Quicksave
{
    /// <summary>
    /// The server is about to save. Every game sends its vessels and then its place, with the same id.
    /// </summary>
    public class QuicksaveCaptureMsgData : QuicksaveBaseMsgData
    {
        /// <inheritdoc />
        internal QuicksaveCaptureMsgData() { }
        public override QuicksaveMessageType QuicksaveMessageType => QuicksaveMessageType.Capture;

        public int Id;

        public override string ClassName { get; } = nameof(QuicksaveCaptureMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg) => lidgrenMsg.Write(Id);

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg) => Id = lidgrenMsg.ReadInt32();

        internal override int InternalGetMessageSize() => sizeof(int);
    }
}
