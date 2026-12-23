using Lidgren.Network;
using LmpCommon.Logbook;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;
using System;

namespace LmpCommon.Message.Data.Logbook
{
    /// <summary>
    /// A player adds, changes, ticks off or deletes a goal of the own agency.
    /// </summary>
    public class LogbookGoalChangeMsgData : LogbookBaseMsgData
    {
        /// <inheritdoc />
        internal LogbookGoalChangeMsgData() { }
        public override LogbookMessageType LogbookMessageType => LogbookMessageType.GoalChange;

        public GoalAction Action;
        public Guid GoalId;
        /// <summary>Only for a new or changed goal</summary>
        public string Text = string.Empty;

        public override string ClassName { get; } = nameof(LogbookGoalChangeMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            lidgrenMsg.Write((byte)Action);
            GuidUtil.Serialize(GoalId, lidgrenMsg);
            lidgrenMsg.Write(Text);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            Action = (GoalAction)lidgrenMsg.ReadByte();
            GoalId = GuidUtil.Deserialize(lidgrenMsg);
            Text = lidgrenMsg.ReadString();
        }

        internal override int InternalGetMessageSize() => sizeof(byte) + GuidUtil.ByteSize + Text.GetByteCount();
    }
}
