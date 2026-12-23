using Lidgren.Network;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Warp
{
    public enum SharedClockAction { Ready, Propose, Accept, Decline, Stop, Wish, Limit, Back, GoOn, PhysicsLimit }

    public class SharedClockRequestMsgData : WarpBaseMsgData
    {
        /// <inheritdoc />
        internal SharedClockRequestMsgData() { }
        public override WarpMessageType WarpMessageType => WarpMessageType.SharedClockRequest;

        public SharedClockAction Action;
        /// <summary>The proposal that an answer is for</summary>
        public int Id;
        public double Rate;
        /// <summary>Universal time to stop at, or 0</summary>
        public double Target;
        /// <summary>The proposal is for the warp that also works in the atmosphere</summary>
        public bool Physics;

        public override string ClassName { get; } = nameof(SharedClockRequestMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);

            lidgrenMsg.Write((byte)Action);
            lidgrenMsg.Write(Id);
            lidgrenMsg.Write(Rate);
            lidgrenMsg.Write(Target);
            lidgrenMsg.Write(Physics);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);

            Action = (SharedClockAction)lidgrenMsg.ReadByte();
            Id = lidgrenMsg.ReadInt32();
            Rate = lidgrenMsg.ReadDouble();
            Target = lidgrenMsg.ReadDouble();
            Physics = lidgrenMsg.ReadBoolean();
        }

        internal override int InternalGetMessageSize() =>
            base.InternalGetMessageSize() + sizeof(byte) * 2 + sizeof(int) + sizeof(double) * 2;
    }
}
