using LmpClient.Base;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Time;
using System;

namespace LmpClient.Systems.VesselPositionSys
{
    public class PositionUpdateQueue : CachedConcurrentQueue<VesselPositionUpdate, VesselPositionMsgData>
    {
        /// <summary>The clock of the player who sent the last message.</summary>
        public PlaybackClock Clock { get; set; }

        /// <summary>
        /// Tells the clock of the player who sent this, and remembers at which progress of that player to show it.
        /// </summary>
        public void Enqueue(VesselPositionMsgData msgData, PlaybackClock clock, double progress)
        {
            Clock = clock;
            _progress = progress;
            Enqueue(msgData);
        }

        private double _progress;

        protected override void AssignFromMessage(VesselPositionUpdate value, VesselPositionMsgData msgData)
        {
            value.VesselId = msgData.VesselId;
            value.SubspaceId = msgData.SubspaceId;
            value.BodyIndex = msgData.BodyIndex;
            value.HeightFromTerrain = msgData.HeightFromTerrain;
            value.PingSec = msgData.PingSec;
            value.Landed = msgData.Landed;
            value.Splashed = msgData.Splashed;
            value.GameTimeStamp = msgData.GameTime;
            value.Clock = Clock;
            value.Progress = _progress;
            value.HackingGravity = msgData.HackingGravity;

            Array.Copy(msgData.SrfRelRotation, value.SrfRelRotation, 4);
            Array.Copy(msgData.LatLonAlt, value.LatLonAlt, 3);
            Array.Copy(msgData.VelocityVector, value.VelocityVector, 3);
            Array.Copy(msgData.NormalVector, value.NormalVector, 3);
            Array.Copy(msgData.Orbit, value.Orbit, 8);
            Array.Copy(msgData.CenterOfMass, value.CenterOfMass, 3);
        }
    }
}
