using LmpCommon.Aboard;
using LmpCommon.Message.Data.Aboard;
using System;
using UnityEngine;

namespace LmpClient.Systems.Aboard
{
    /// <summary>
    /// The newest report of another player aboard our vessel.
    /// </summary>
    public class PlayerAboard
    {
        public Guid VesselId;
        public string PlayerName;
        public string KerbalName;
        public uint PartFlightId;
        public int SeatIndex;
        public AboardPosture Posture;
        public Vector3 Position;
        public Quaternion Rotation;
        public float ReceivedAt;

        /// <summary>
        /// Came aboard through a hatch and did not sit since then, so there is no way from a seat to its place
        /// </summary>
        public bool CameOnFoot;

        /// <param name="earlier">The report before this one, null when the player was not aboard</param>
        public PlayerAboard(AboardStateMsgData state, PlayerAboard earlier)
        {
            CameOnFoot = state.Posture != AboardPosture.Seated && (earlier == null || earlier.CameOnFoot);
            VesselId = state.VesselId;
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
