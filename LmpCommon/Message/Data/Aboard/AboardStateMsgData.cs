using Lidgren.Network;
using LmpCommon.Aboard;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Aboard
{
    /// <summary>
    /// Where the kerbal of a player is. An empty vessel id means that the player left.
    /// </summary>
    public class AboardStateMsgData : AboardBaseMsgData
    {
        /// <inheritdoc />
        internal AboardStateMsgData() { }
        public override AboardMessageType AboardMessageType => AboardMessageType.State;

        /// <summary>
        /// Empty for a player without a kerbal
        /// </summary>
        public string KerbalName = string.Empty;
        public uint PartFlightId;
        public int SeatIndex;
        public AboardPosture Posture;

        /// <summary>
        /// Only out of the seat: where the feet are, relative to the interior of the part
        /// </summary>
        public float[] Position = new float[3];
        public float[] Rotation = new float[4];

        public override string ClassName { get; } = nameof(AboardStateMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);

            lidgrenMsg.Write(KerbalName);
            lidgrenMsg.Write(PartFlightId);
            lidgrenMsg.Write(SeatIndex);
            lidgrenMsg.Write((byte)Posture);
            if (Posture == AboardPosture.Seated) return;

            for (var i = 0; i < 3; i++)
                lidgrenMsg.Write(Position[i]);
            for (var i = 0; i < 4; i++)
                lidgrenMsg.Write(Rotation[i]);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);

            KerbalName = lidgrenMsg.ReadString();
            PartFlightId = lidgrenMsg.ReadUInt32();
            SeatIndex = lidgrenMsg.ReadInt32();
            Posture = (AboardPosture)lidgrenMsg.ReadByte();
            if (Posture == AboardPosture.Seated) return;

            for (var i = 0; i < 3; i++)
                Position[i] = lidgrenMsg.ReadFloat();
            for (var i = 0; i < 4; i++)
                Rotation[i] = lidgrenMsg.ReadFloat();
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + KerbalName.GetByteCount() + sizeof(uint) + sizeof(int) + sizeof(AboardPosture) +
                   (Posture == AboardPosture.Seated ? 0 : sizeof(float) * 7);
        }
    }
}
