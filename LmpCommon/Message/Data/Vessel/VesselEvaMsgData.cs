using Lidgren.Network;
using LmpCommon.Eva;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Vessel
{
    /// <summary>
    /// How a kerbal on EVA looks. The player who moves the kerbal sends it on every change and repeats it now and then.
    /// </summary>
    public class VesselEvaMsgData : VesselBaseMsgData
    {
        internal VesselEvaMsgData() { }

        public EvaLook Look;

        public override VesselMessageType VesselMessageType => VesselMessageType.Eva;

        public override string ClassName { get; } = nameof(VesselEvaMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);

            lidgrenMsg.Write((byte)Look.Pose);
            lidgrenMsg.Write((byte)Look.Gear);
            lidgrenMsg.Write((byte)Look.Thrust);
            lidgrenMsg.Write(Look.SideStep);
            lidgrenMsg.Write(Look.Speed);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);

            Look.Pose = (EvaPose)lidgrenMsg.ReadByte();
            Look.Gear = (EvaGear)lidgrenMsg.ReadByte();
            Look.Thrust = (EvaThrust)lidgrenMsg.ReadByte();
            Look.SideStep = lidgrenMsg.ReadSByte();
            Look.Speed = lidgrenMsg.ReadByte();
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + sizeof(byte) * 4 + sizeof(sbyte);
        }
    }
}
