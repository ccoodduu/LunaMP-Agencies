using Lidgren.Network;
using LmpCommon.Aboard;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;
using System;

namespace LmpCommon.Message.Data.Aboard
{
    /// <summary>
    /// The engineer or the navigator pressed something that happens in the game of the pilot.
    /// </summary>
    public class AboardOrderMsgData : AboardBaseMsgData
    {
        /// <inheritdoc />
        internal AboardOrderMsgData() { }
        public override AboardMessageType AboardMessageType => AboardMessageType.Order;

        public OrderKind Kind;

        /// <summary>
        /// The part whose menu it is, the tank that gets something, or the part of another vessel that is the target. 0 without one
        /// </summary>
        public uint PartFlightId;

        /// <summary>
        /// The tank that gives something
        /// </summary>
        public uint FromPartFlightId;

        /// <summary>
        /// The number of the module in the part, of the action group or of the stage
        /// </summary>
        public int Index;

        /// <summary>
        /// The button, the field, the resource, the planet that is the target, or why nothing was dropped
        /// </summary>
        public string Name;

        /// <summary>
        /// The new value of a field, whether a tank is open, how much to pump, how much earlier a tank is emptied (0: as at first), the parts of the
        /// stages, or the target before
        /// </summary>
        public string Value;

        /// <summary>
        /// The vessel that is the target, or empty
        /// </summary>
        public Guid TargetVesselId;

        public override string ClassName { get; } = nameof(AboardOrderMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write((byte)Kind);
            lidgrenMsg.Write(PartFlightId);
            lidgrenMsg.Write(FromPartFlightId);
            lidgrenMsg.Write(Index);
            lidgrenMsg.Write(Name ?? string.Empty);
            lidgrenMsg.Write(Value ?? string.Empty);
            GuidUtil.Serialize(TargetVesselId, lidgrenMsg);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            Kind = (OrderKind)lidgrenMsg.ReadByte();
            PartFlightId = lidgrenMsg.ReadUInt32();
            FromPartFlightId = lidgrenMsg.ReadUInt32();
            Index = lidgrenMsg.ReadInt32();
            Name = lidgrenMsg.ReadString();
            Value = lidgrenMsg.ReadString();
            TargetVesselId = GuidUtil.Deserialize(lidgrenMsg);
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + sizeof(byte) + sizeof(uint) * 2 + sizeof(int) + Name.GetByteCount() + Value.GetByteCount() + GuidUtil.ByteSize;
        }
    }
}
