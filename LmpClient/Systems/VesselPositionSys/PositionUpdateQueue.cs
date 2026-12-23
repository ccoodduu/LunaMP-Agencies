using LmpClient.Base;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Time;
using System;
using System.Diagnostics;

namespace LmpClient.Systems.VesselPositionSys
{
    public class PositionUpdateQueue : CachedConcurrentQueue<VesselPositionUpdate, VesselPositionMsgData>
    {
        /// <summary>
        /// A clock that never jumps and that every thread can read.
        /// </summary>
        public static double RealTime => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

        public PlaybackClock Clock { get; } = new PlaybackClock();

        public override void Enqueue(VesselPositionMsgData msgData)
        {
            Clock.Received(msgData.GameTime, RealTime);
            base.Enqueue(msgData);
        }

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
            value.HackingGravity = msgData.HackingGravity;

            Array.Copy(msgData.SrfRelRotation, value.SrfRelRotation, 4);
            Array.Copy(msgData.LatLonAlt, value.LatLonAlt, 3);
            Array.Copy(msgData.VelocityVector, value.VelocityVector, 3);
            Array.Copy(msgData.NormalVector, value.NormalVector, 3);
            Array.Copy(msgData.Orbit, value.Orbit, 8);
        }
    }
}
