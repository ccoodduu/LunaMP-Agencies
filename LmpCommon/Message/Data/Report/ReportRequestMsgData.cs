using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;
using System.Linq;

namespace LmpCommon.Message.Data.Report
{
    /// <summary>
    /// To every game, also to the one that asked
    /// </summary>
    public class ReportRequestMsgData : ReportBaseMsgData
    {
        /// <inheritdoc />
        internal ReportRequestMsgData() { }
        public override ReportMessageType ReportMessageType => ReportMessageType.Request;

        public int ReportId;

        /// <summary>
        /// Empty when the host asks on the server
        /// </summary>
        public string AskedBy = string.Empty;

        /// <summary>
        /// The clock with which the server writes its log, in ticks
        /// </summary>
        public long ServerTime;

        public bool LeaveOutChat;

        /// <summary>
        /// The parts stay on the server, because they tell about craft that are hidden from the player who asks
        /// </summary>
        public bool StaysOnServer;

        /// <summary>
        /// Whose games are asked
        /// </summary>
        public string[] Players = new string[0];

        public override string ClassName { get; } = nameof(ReportRequestMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            lidgrenMsg.Write(ReportId);
            lidgrenMsg.Write(AskedBy);
            lidgrenMsg.Write(ServerTime);
            lidgrenMsg.Write(LeaveOutChat);
            lidgrenMsg.Write(StaysOnServer);
            lidgrenMsg.WritePadBits();
            lidgrenMsg.Write((ushort)Players.Length);
            foreach (var player in Players) lidgrenMsg.Write(player);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            ReportId = lidgrenMsg.ReadInt32();
            AskedBy = lidgrenMsg.ReadString();
            ServerTime = lidgrenMsg.ReadInt64();
            LeaveOutChat = lidgrenMsg.ReadBoolean();
            StaysOnServer = lidgrenMsg.ReadBoolean();
            lidgrenMsg.SkipPadBits();
            Players = new string[lidgrenMsg.ReadUInt16()];
            for (var i = 0; i < Players.Length; i++) Players[i] = lidgrenMsg.ReadString();
        }

        internal override int InternalGetMessageSize() =>
            sizeof(int) + AskedBy.GetByteCount() + sizeof(long) + sizeof(byte) + sizeof(ushort) + Players.Sum(p => p.GetByteCount());
    }
}
