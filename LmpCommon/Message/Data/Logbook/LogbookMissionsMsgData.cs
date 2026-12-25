using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;
using LmpCommon.Missions;
using System.Linq;

namespace LmpCommon.Message.Data.Logbook
{
    /// <summary>
    /// Always all steps of the first missions that the receiver's agency has done.
    /// </summary>
    public class LogbookMissionsMsgData : LogbookBaseMsgData
    {
        /// <inheritdoc />
        internal LogbookMissionsMsgData() { }
        public override LogbookMessageType LogbookMessageType => LogbookMessageType.Missions;

        /// <summary>New objects for every message that arrives, so they may be kept</summary>
        public MissionTick[] Ticks = new MissionTick[0];

        public override string ClassName { get; } = nameof(LogbookMissionsMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            lidgrenMsg.Write((byte)Ticks.Length);
            foreach (var tick in Ticks)
            {
                lidgrenMsg.Write((byte)tick.Mission);
                lidgrenMsg.Write((byte)tick.Step);
                lidgrenMsg.Write(tick.Players);
                lidgrenMsg.Write(tick.Time);
            }
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            Ticks = new MissionTick[lidgrenMsg.ReadByte()];
            for (var i = 0; i < Ticks.Length; i++)
                Ticks[i] = new MissionTick { Mission = (MissionId)lidgrenMsg.ReadByte(), Step = lidgrenMsg.ReadByte(), Players = lidgrenMsg.ReadString(), Time = lidgrenMsg.ReadDouble() };
        }

        internal override int InternalGetMessageSize() => sizeof(byte) + Ticks.Sum(t => sizeof(byte) * 2 + t.Players.GetByteCount() + sizeof(double));
    }
}
