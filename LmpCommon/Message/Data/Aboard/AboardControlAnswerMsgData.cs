using Lidgren.Network;
using LmpCommon.Aboard;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Aboard
{
    /// <summary>
    /// The pilot gives the controls or a role to the player, or refuses. Giving needs no request. Refusing a role that the player has takes it back.
    /// </summary>
    public class AboardControlAnswerMsgData : AboardBaseMsgData
    {
        /// <inheritdoc />
        internal AboardControlAnswerMsgData() { }
        public override AboardMessageType AboardMessageType => AboardMessageType.ControlAnswer;

        public AboardRole Role;
        public bool Granted;

        /// <summary>
        /// The pilot said nothing and the game answers
        /// </summary>
        public bool TimeIsOver;

        public override string ClassName { get; } = nameof(AboardControlAnswerMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write((byte)Role);
            lidgrenMsg.Write(Granted);
            lidgrenMsg.Write(TimeIsOver);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            Role = (AboardRole)lidgrenMsg.ReadByte();
            Granted = lidgrenMsg.ReadBoolean();
            TimeIsOver = lidgrenMsg.ReadBoolean();
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + sizeof(byte) + sizeof(bool) * 2;
        }
    }
}
