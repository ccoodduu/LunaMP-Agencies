using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using System.Collections.Concurrent;

namespace LmpClient.Systems.VesselFlightPlanSys
{
    public class VesselFlightPlanMessageHandler : SubSystem<VesselFlightPlanSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (msg.Data is VesselFlightPlanMsgData plan) System.Received(plan.VesselId, plan.Maneuvers);
        }
    }
}
