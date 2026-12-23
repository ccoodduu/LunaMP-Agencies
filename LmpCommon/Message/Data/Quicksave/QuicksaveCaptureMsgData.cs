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
        /// <summary>
        /// The universal time at which all do that. The save has one clock, and a vessel under thrust that was taken earlier would only
        /// coast for the difference.
        /// </summary>
        public double Time;

        public override string ClassName { get; } = nameof(QuicksaveCaptureMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            lidgrenMsg.Write(Id);
            lidgrenMsg.Write(Time);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            Id = lidgrenMsg.ReadInt32();
            Time = lidgrenMsg.ReadDouble();
        }

        internal override int InternalGetMessageSize() => sizeof(int) + sizeof(double);
    }
}
