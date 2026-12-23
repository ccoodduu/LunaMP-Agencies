using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;
using System.Linq;

namespace LmpCommon.Message.Data.Aboard
{
    /// <summary>
    /// Which player was which kerbal last. All of them for a player who joins, later each one that changes.
    /// </summary>
    public class AboardMemoryMsgData : AboardBaseMsgData
    {
        /// <inheritdoc />
        internal AboardMemoryMsgData() { }
        public override AboardMessageType AboardMessageType => AboardMessageType.Memory;

        public string[] Kerbals = new string[0];
        public string[] Players = new string[0];

        public override string ClassName { get; } = nameof(AboardMemoryMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write(Kerbals.Length);
            for (var i = 0; i < Kerbals.Length; i++)
            {
                lidgrenMsg.Write(Kerbals[i]);
                lidgrenMsg.Write(Players[i]);
            }
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            var count = lidgrenMsg.ReadInt32();
            Kerbals = new string[count];
            Players = new string[count];
            for (var i = 0; i < count; i++)
            {
                Kerbals[i] = lidgrenMsg.ReadString();
                Players[i] = lidgrenMsg.ReadString();
            }
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + sizeof(int) + Kerbals.Concat(Players).Sum(name => name.GetByteCount());
        }
    }
}
