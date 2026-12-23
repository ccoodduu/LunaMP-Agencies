using Lidgren.Network;
using LmpCommon.Logbook;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;
using System.Linq;

namespace LmpCommon.Message.Data.Logbook
{
    /// <summary>
    /// Entries of the mission log, oldest first.
    /// </summary>
    public class LogbookEntriesMsgData : LogbookBaseMsgData
    {
        /// <inheritdoc />
        internal LogbookEntriesMsgData() { }
        public override LogbookMessageType LogbookMessageType => LogbookMessageType.Entries;

        /// <summary>The answer to a request: what the client had before is no longer valid</summary>
        public bool FromStart;
        /// <summary>New objects for every message that arrives, so they may be kept</summary>
        public MissionLogEntry[] Entries = new MissionLogEntry[0];

        public override string ClassName { get; } = nameof(LogbookEntriesMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            lidgrenMsg.Write(FromStart);
            lidgrenMsg.Write((ushort)Entries.Length);
            foreach (var entry in Entries)
            {
                lidgrenMsg.Write((byte)entry.Kind);
                lidgrenMsg.Write(entry.Time);
                GuidUtil.Serialize(entry.Agency, lidgrenMsg);
                lidgrenMsg.Write(entry.Player);
                lidgrenMsg.Write(entry.OtherPlayer);
                lidgrenMsg.Write(entry.Subject);
                lidgrenMsg.Write(entry.OtherVessel);
                lidgrenMsg.Write(entry.Body);
                lidgrenMsg.Write(entry.Value);
                lidgrenMsg.Write(entry.First);
            }
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            FromStart = lidgrenMsg.ReadBoolean();
            Entries = new MissionLogEntry[lidgrenMsg.ReadUInt16()];
            for (var i = 0; i < Entries.Length; i++)
            {
                Entries[i] = new MissionLogEntry
                {
                    Kind = (MissionLogKind)lidgrenMsg.ReadByte(),
                    Time = lidgrenMsg.ReadDouble(),
                    Agency = GuidUtil.Deserialize(lidgrenMsg),
                    Player = lidgrenMsg.ReadString(),
                    OtherPlayer = lidgrenMsg.ReadString(),
                    Subject = lidgrenMsg.ReadString(),
                    OtherVessel = lidgrenMsg.ReadString(),
                    Body = lidgrenMsg.ReadString(),
                    Value = lidgrenMsg.ReadInt32(),
                    First = lidgrenMsg.ReadBoolean()
                };
            }
        }

        internal override int InternalGetMessageSize() => sizeof(bool) + sizeof(ushort) + Entries.Sum(e =>
            sizeof(byte) + sizeof(double) + GuidUtil.ByteSize + e.Player.GetByteCount() + e.OtherPlayer.GetByteCount() + e.Subject.GetByteCount() +
            e.OtherVessel.GetByteCount() + e.Body.GetByteCount() + sizeof(int) + sizeof(bool));
    }
}
