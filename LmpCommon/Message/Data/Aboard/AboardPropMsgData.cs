using Lidgren.Network;
using LmpCommon.Aboard;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Aboard
{
    /// <summary>
    /// A player took a thing in the cabin into the hands, let it go, or used it up. While it moves after that, its place is repeated.
    /// </summary>
    public class AboardPropMsgData : AboardBaseMsgData
    {
        /// <inheritdoc />
        internal AboardPropMsgData() { }
        public override AboardMessageType AboardMessageType => AboardMessageType.Prop;

        /// <summary>
        /// The part whose interior the thing belongs to, and its number there
        /// </summary>
        public uint PartFlightId;
        public int Index;

        public PropState State;

        /// <summary>
        /// Only for a loose thing: the part it is in now, and where it is relative to the interior of that part
        /// </summary>
        public uint AtPartFlightId;
        public float[] Position = new float[3];
        public float[] Rotation = new float[4];

        public override string ClassName { get; } = nameof(AboardPropMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write(PartFlightId);
            lidgrenMsg.Write(Index);
            lidgrenMsg.Write((byte)State);
            if (State != PropState.Loose) return;

            lidgrenMsg.Write(AtPartFlightId);
            foreach (var value in Position) lidgrenMsg.Write(value);
            foreach (var value in Rotation) lidgrenMsg.Write(value);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            PartFlightId = lidgrenMsg.ReadUInt32();
            Index = lidgrenMsg.ReadInt32();
            State = (PropState)lidgrenMsg.ReadByte();
            if (State != PropState.Loose) return;

            AtPartFlightId = lidgrenMsg.ReadUInt32();
            for (var i = 0; i < Position.Length; i++) Position[i] = lidgrenMsg.ReadFloat();
            for (var i = 0; i < Rotation.Length; i++) Rotation[i] = lidgrenMsg.ReadFloat();
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + sizeof(uint) + sizeof(int) + sizeof(byte) +
                   (State == PropState.Loose ? sizeof(uint) + sizeof(float) * (Position.Length + Rotation.Length) : 0);
        }
    }
}
