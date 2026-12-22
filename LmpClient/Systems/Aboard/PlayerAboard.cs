using LmpCommon.Aboard;
using LmpCommon.Message.Data.Aboard;
using UnityEngine;

namespace LmpClient.Systems.Aboard
{
    /// <summary>
    /// The newest report of another player aboard our vessel.
    /// </summary>
    public class PlayerAboard
    {
        public string PlayerName;
        public string KerbalName;
        public uint PartFlightId;
        public int SeatIndex;
        public AboardPosture Posture;
        public Vector3 Position;
        public Quaternion Rotation;
        public float ReceivedAt;

        public PlayerAboard(AboardStateMsgData state)
        {
            PlayerName = state.PlayerName;
            KerbalName = state.KerbalName;
            PartFlightId = state.PartFlightId;
            SeatIndex = state.SeatIndex;
            Posture = state.Posture;
            Position = new Vector3(state.Position[0], state.Position[1], state.Position[2]);
            Rotation = new Quaternion(state.Rotation[0], state.Rotation[1], state.Rotation[2], state.Rotation[3]);
            ReceivedAt = Time.realtimeSinceStartup;
        }
    }
}
