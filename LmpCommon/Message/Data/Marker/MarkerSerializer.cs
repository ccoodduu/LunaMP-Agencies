using Lidgren.Network;
using LmpCommon.Markers;
using LmpCommon.Message.Base;

namespace LmpCommon.Message.Data.Marker
{
    internal static class MarkerSerializer
    {
        internal static void Write(this NetOutgoingMessage lidgrenMsg, SharedMarker marker)
        {
            GuidUtil.Serialize(marker.Id, lidgrenMsg);
            lidgrenMsg.Write(marker.Text);
            lidgrenMsg.Write(marker.Player);
            lidgrenMsg.Write(marker.ChangedBy);
            GuidUtil.Serialize(marker.OwnerAgencyId, lidgrenMsg);
            GuidUtil.Serialize(marker.AgencyId, lidgrenMsg);
            lidgrenMsg.Write(marker.Body);
            lidgrenMsg.Write(marker.Latitude);
            lidgrenMsg.Write(marker.Longitude);
            lidgrenMsg.Write(marker.Altitude);
            lidgrenMsg.Write(marker.InSpace);
        }

        internal static SharedMarker ReadMarker(this NetIncomingMessage lidgrenMsg) => new SharedMarker
        {
            Id = GuidUtil.Deserialize(lidgrenMsg),
            Text = lidgrenMsg.ReadString(),
            Player = lidgrenMsg.ReadString(),
            ChangedBy = lidgrenMsg.ReadString(),
            OwnerAgencyId = GuidUtil.Deserialize(lidgrenMsg),
            AgencyId = GuidUtil.Deserialize(lidgrenMsg),
            Body = lidgrenMsg.ReadString(),
            Latitude = lidgrenMsg.ReadDouble(),
            Longitude = lidgrenMsg.ReadDouble(),
            Altitude = lidgrenMsg.ReadDouble(),
            InSpace = lidgrenMsg.ReadBoolean(),
        };

        internal static int GetByteCount(this SharedMarker marker) => GuidUtil.ByteSize * 3 + marker.Text.GetByteCount() + marker.Player.GetByteCount() + marker.ChangedBy.GetByteCount() +
                                                                       marker.Body.GetByteCount() + sizeof(double) * 3 + sizeof(bool);
    }
}
