using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.ShareProgress
{
    /// <summary>
    /// Data packet for sending science changes between clients.
    /// </summary>
    public class ShareProgressScienceMsgData : ShareProgressBaseMsgData
    {
        /// <inheritdoc />
        internal ShareProgressScienceMsgData() { }
        public override ShareProgressMessageType ShareProgressMessageType => ShareProgressMessageType.ScienceUpdate;

        /// <summary>The total of the agency. In a message to the server what the sender shows, only for the log</summary>
        public float Science;
        public string Reason;
        /// <summary>What the sender added. Only to the server, see <see cref="LmpCommon.Agency.SharedTotal"/></summary>
        public float Change;
        /// <summary>How many changes of the player who gets this message are in the total. Only from the server</summary>
        public int Counted;

        public override string ClassName { get; } = nameof(ShareProgressScienceMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);

            lidgrenMsg.Write(Science);
            lidgrenMsg.Write(Reason);
            lidgrenMsg.Write(Change);
            lidgrenMsg.Write(Counted);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);

            Science = lidgrenMsg.ReadFloat();
            Reason = lidgrenMsg.ReadString();
            Change = lidgrenMsg.ReadFloat();
            Counted = lidgrenMsg.ReadInt32();
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + sizeof(float) * 2 + Reason.GetByteCount() + sizeof(int);
        }
    }
}
