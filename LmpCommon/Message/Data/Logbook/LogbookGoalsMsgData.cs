using Lidgren.Network;
using LmpCommon.Logbook;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;
using System.Linq;

namespace LmpCommon.Message.Data.Logbook
{
    /// <summary>
    /// Always the whole list of the receiver's agency.
    /// </summary>
    public class LogbookGoalsMsgData : LogbookBaseMsgData
    {
        /// <inheritdoc />
        internal LogbookGoalsMsgData() { }
        public override LogbookMessageType LogbookMessageType => LogbookMessageType.Goals;

        /// <summary>New objects for every message that arrives, so they may be kept</summary>
        public Goal[] Goals = new Goal[0];

        public override string ClassName { get; } = nameof(LogbookGoalsMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            lidgrenMsg.Write((ushort)Goals.Length);
            foreach (var goal in Goals)
            {
                GuidUtil.Serialize(goal.Id, lidgrenMsg);
                lidgrenMsg.Write(goal.Text);
                lidgrenMsg.Write(goal.Player);
                lidgrenMsg.Write(goal.Done);
                lidgrenMsg.Write(goal.DoneBy);
                lidgrenMsg.Write(goal.DoneTime);
            }
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            Goals = new Goal[lidgrenMsg.ReadUInt16()];
            for (var i = 0; i < Goals.Length; i++)
            {
                Goals[i] = new Goal
                {
                    Id = GuidUtil.Deserialize(lidgrenMsg),
                    Text = lidgrenMsg.ReadString(),
                    Player = lidgrenMsg.ReadString(),
                    Done = lidgrenMsg.ReadBoolean(),
                    DoneBy = lidgrenMsg.ReadString(),
                    DoneTime = lidgrenMsg.ReadDouble()
                };
            }
        }

        internal override int InternalGetMessageSize() => sizeof(ushort) + Goals.Sum(g =>
            GuidUtil.ByteSize + g.Text.GetByteCount() + g.Player.GetByteCount() + sizeof(bool) + g.DoneBy.GetByteCount() + sizeof(double));
    }
}
