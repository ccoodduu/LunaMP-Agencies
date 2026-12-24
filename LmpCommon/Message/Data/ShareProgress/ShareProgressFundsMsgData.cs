using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.ShareProgress
{
    /// <summary>
    /// Data packet for sending funds changes between clients.
    /// </summary>
    public class ShareProgressFundsMsgData : ShareProgressBaseMsgData
    {
        /// <inheritdoc />
        internal ShareProgressFundsMsgData() { }
        public override ShareProgressMessageType ShareProgressMessageType => ShareProgressMessageType.FundsUpdate;

        /// <summary>The total of the agency. In a message to the server what the sender shows, only for the log</summary>
        public double Funds;
        public string Reason;
        /// <summary>What the sender added. Only to the server, see <see cref="LmpCommon.Agency.SharedTotal"/></summary>
        public double Change;
        /// <summary>How many changes of the player who gets this message are in the total. Only from the server</summary>
        public int Counted;

        public override string ClassName { get; } = nameof(ShareProgressFundsMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);

            lidgrenMsg.Write(Funds);
            lidgrenMsg.Write(Reason);
            lidgrenMsg.Write(Change);
            lidgrenMsg.Write(Counted);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);

            Funds = lidgrenMsg.ReadDouble();
            Reason = lidgrenMsg.ReadString();
            Change = lidgrenMsg.ReadDouble();
            Counted = lidgrenMsg.ReadInt32();
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + sizeof(double) * 2 + Reason.GetByteCount() + sizeof(int);
        }
    }
}
