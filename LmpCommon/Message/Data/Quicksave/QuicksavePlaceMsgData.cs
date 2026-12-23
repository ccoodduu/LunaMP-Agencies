using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;
using LmpCommon.Quicksave;

namespace LmpCommon.Message.Data.Quicksave
{
    /// <summary>
    /// From a client: this is where I am, for the save with this id. From the server after going back: this is where you were.
    /// </summary>
    public class QuicksavePlaceMsgData : QuicksaveBaseMsgData
    {
        /// <inheritdoc />
        internal QuicksavePlaceMsgData() { }
        public override QuicksaveMessageType QuicksaveMessageType => QuicksaveMessageType.Place;

        public int Id;
        /// <summary>The universal time at which the client took its vessels</summary>
        public double Time;
        /// <summary>A new object for every message that arrives, so it may be kept</summary>
        public PlayerPlace Place = new PlayerPlace();

        public override string ClassName { get; } = nameof(QuicksavePlaceMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            lidgrenMsg.Write(Id);
            lidgrenMsg.Write(Time);
            lidgrenMsg.Write((byte)Place.Scene);
            GuidUtil.Serialize(Place.VesselId, lidgrenMsg);
            lidgrenMsg.Write(Place.Kerbal);
            lidgrenMsg.Write(Place.Flies);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            Id = lidgrenMsg.ReadInt32();
            Time = lidgrenMsg.ReadDouble();
            Place = new PlayerPlace
            {
                Scene = (PlaceScene)lidgrenMsg.ReadByte(),
                VesselId = GuidUtil.Deserialize(lidgrenMsg),
                Kerbal = lidgrenMsg.ReadString(),
                Flies = lidgrenMsg.ReadBoolean()
            };
        }

        internal override int InternalGetMessageSize() => sizeof(int) + sizeof(double) + sizeof(byte) * 2 + GuidUtil.ByteSize + Place.Kerbal.GetByteCount();
    }
}
