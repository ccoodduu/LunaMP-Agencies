using Lidgren.Network;
using LmpCommon.Maneuvers;
using LmpCommon.Message.Types;
using System.IO;

namespace LmpCommon.Message.Data.Vessel
{
    /// <summary>
    /// All maneuver nodes of a vessel. None means that the pilot removed them.
    /// </summary>
    public class VesselFlightPlanMsgData : VesselBaseMsgData
    {
        /// <inheritdoc />
        internal VesselFlightPlanMsgData() { }
        public override VesselMessageType VesselMessageType => VesselMessageType.FlightPlan;

        public PlannedManeuver[] Maneuvers = new PlannedManeuver[0];

        public override string ClassName { get; } = nameof(VesselFlightPlanMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);

            lidgrenMsg.Write(Maneuvers.Length);
            foreach (var maneuver in Maneuvers)
            {
                lidgrenMsg.Write(maneuver.Time);
                lidgrenMsg.Write(maneuver.Radial);
                lidgrenMsg.Write(maneuver.Normal);
                lidgrenMsg.Write(maneuver.Prograde);
            }
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);

            var count = lidgrenMsg.ReadInt32();
            if (count < 0 || count > (lidgrenMsg.LengthBits - lidgrenMsg.Position) / (sizeof(double) * 4 * 8)) throw new InvalidDataException();
            Maneuvers = new PlannedManeuver[count];
            for (var i = 0; i < Maneuvers.Length; i++)
                Maneuvers[i] = new PlannedManeuver(lidgrenMsg.ReadDouble(), lidgrenMsg.ReadDouble(), lidgrenMsg.ReadDouble(), lidgrenMsg.ReadDouble());
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + sizeof(int) + sizeof(double) * 4 * Maneuvers.Length;
        }
    }
}
