using Lidgren.Network;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Aboard
{
    /// <summary>
    /// The pilot gives the controls to the player, or refuses. Giving them needs no request.
    /// </summary>
    public class AboardControlAnswerMsgData : AboardBaseMsgData
    {
        /// <inheritdoc />
        internal AboardControlAnswerMsgData() { }
        public override AboardMessageType AboardMessageType => AboardMessageType.ControlAnswer;

        public bool Granted;

        /// <summary>
        /// The pilot said nothing and the game answers
        /// </summary>
        public bool TimeIsOver;

        public override string ClassName { get; } = nameof(AboardControlAnswerMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write(Granted);
            lidgrenMsg.Write(TimeIsOver);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            Granted = lidgrenMsg.ReadBoolean();
            TimeIsOver = lidgrenMsg.ReadBoolean();
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + sizeof(bool) * 2;
        }
    }
}
