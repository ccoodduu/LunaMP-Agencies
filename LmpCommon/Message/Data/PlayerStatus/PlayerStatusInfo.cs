using Lidgren.Network;
using LmpCommon.Ksc;
using LmpCommon.Message.Base;

namespace LmpCommon.Message.Data.PlayerStatus
{
    public class PlayerStatusInfo
    {
        public string PlayerName;
        public string VesselText;
        public string StatusText;
        public KscBuilding Building;

        public void Serialize(NetOutgoingMessage lidgrenMsg)
        {
            lidgrenMsg.Write(PlayerName);
            lidgrenMsg.Write(VesselText);
            lidgrenMsg.Write(StatusText);
            lidgrenMsg.Write((byte)Building);
        }

        public void Deserialize(NetIncomingMessage lidgrenMsg)
        {
            PlayerName = lidgrenMsg.ReadString();
            VesselText = lidgrenMsg.ReadString();
            StatusText = lidgrenMsg.ReadString();
            Building = (KscBuilding)lidgrenMsg.ReadByte();
        }

        public int GetByteCount()
        {
            return PlayerName.GetByteCount() + VesselText.GetByteCount() + StatusText.GetByteCount() + sizeof(byte);
        }
    }
}
