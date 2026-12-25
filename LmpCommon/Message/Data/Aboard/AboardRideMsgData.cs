using Lidgren.Network;
using LmpCommon.Aboard;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Aboard
{
    /// <summary>
    /// From one player to another who comes aboard, or whom the player invites.
    /// </summary>
    public class AboardRideMsgData : AboardBaseMsgData
    {
        /// <inheritdoc />
        internal AboardRideMsgData() { }
        public override AboardMessageType AboardMessageType => AboardMessageType.Ride;

        public RideKind Kind;

        /// <summary>
        /// Who gets this. An invitation goes to all friends
        /// </summary>
        public string OtherPlayer = string.Empty;

        /// <summary>
        /// Who the player is on foot, or will be aboard. Empty without one
        /// </summary>
        public string KerbalName = string.Empty;

        /// <summary>
        /// The name of the vessel, in an invitation
        /// </summary>
        public string CraftName = string.Empty;

        /// <summary>
        /// The kerbal came from the astronaut complex, or its walk, for this flight, and goes home if the vessel does not leave
        /// </summary>
        public bool FromHome;

        public RideRefusal Refusal;

        public override string ClassName { get; } = nameof(AboardRideMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write((byte)Kind);
            lidgrenMsg.Write(OtherPlayer);
            lidgrenMsg.Write(KerbalName);
            lidgrenMsg.Write(CraftName);
            lidgrenMsg.Write((byte)Refusal);
            lidgrenMsg.Write(FromHome);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            Kind = (RideKind)lidgrenMsg.ReadByte();
            OtherPlayer = lidgrenMsg.ReadString();
            KerbalName = lidgrenMsg.ReadString();
            CraftName = lidgrenMsg.ReadString();
            Refusal = (RideRefusal)lidgrenMsg.ReadByte();
            FromHome = lidgrenMsg.ReadBoolean();
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + sizeof(byte) * 2 + sizeof(bool) + OtherPlayer.GetByteCount() + KerbalName.GetByteCount() + CraftName.GetByteCount();
        }
    }
}
