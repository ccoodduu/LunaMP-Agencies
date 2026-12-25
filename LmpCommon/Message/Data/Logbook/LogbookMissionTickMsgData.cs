using Lidgren.Network;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Logbook
{
    /// <summary>
    /// A player ticks or unticks a step of a mission by hand.
    /// </summary>
    public class LogbookMissionTickMsgData : LogbookBaseMsgData
    {
        /// <inheritdoc />
        internal LogbookMissionTickMsgData() { }
        public override LogbookMessageType LogbookMessageType => LogbookMessageType.MissionTick;

        public byte Mission;
        public byte Step;
        public bool Done;

        public override string ClassName { get; } = nameof(LogbookMissionTickMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            lidgrenMsg.Write(Mission);
            lidgrenMsg.Write(Step);
            lidgrenMsg.Write(Done);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            Mission = lidgrenMsg.ReadByte();
            Step = lidgrenMsg.ReadByte();
            Done = lidgrenMsg.ReadBoolean();
        }

        internal override int InternalGetMessageSize() => sizeof(byte) * 2 + sizeof(bool);
    }
}
