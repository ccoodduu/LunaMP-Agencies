using LmpClient.Base;
using LmpCommon.Message.Data.Vessel;
using System;

namespace LmpClient.Systems.VesselProtoSys
{
    public class VesselProtoQueue : CachedConcurrentQueue<VesselProto, VesselProtoMsgData>
    {
        /// <summary>
        /// With many vessels it takes a while to look into the queues of all, and most of the time nothing came.
        /// </summary>
        private static volatile bool _somethingCame;

        public override void Enqueue(VesselProtoMsgData msgData)
        {
            base.Enqueue(msgData);
            _somethingCame = true;
        }

        /// <summary>
        /// Whether a queue may have something in it. Who finds a queue that is not empty has to say so with <see cref="LookAgain"/>.
        /// </summary>
        public static bool TakeWhetherSomethingCame()
        {
            if (!_somethingCame) return false;
            _somethingCame = false;
            return true;
        }

        public static void LookAgain() => _somethingCame = true;

        protected override void AssignFromMessage(VesselProto value, VesselProtoMsgData msgData)
        {
            value.GameTime = msgData.GameTime;
            value.VesselId = msgData.VesselId;
            value.NumBytes = msgData.NumBytes;
            value.ForceReload = msgData.ForceReload;

            if (value.RawData.Length < msgData.NumBytes)
                value.RawData = new byte[msgData.NumBytes];

            Array.Copy(msgData.Data, value.RawData, msgData.NumBytes);
        }
    }
}
