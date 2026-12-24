using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Network;
using LmpClient.Systems.TimeSync;
using LmpCommon.Maneuvers;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using System;

namespace LmpClient.Systems.VesselFlightPlanSys
{
    public class VesselFlightPlanMessageSender : SubSystem<VesselFlightPlanSystem>, IMessageSender
    {
        public void SendMessage(IMessageData msg)
        {
            NetworkSender.QueueOutgoingMessage(MessageFactory.CreateNew<VesselCliMsg>(msg));
        }

        public void SendPlan(Guid vesselId, PlannedManeuver[] plan)
        {
            var data = NetworkMain.CliMsgFactory.CreateNewMessageData<VesselFlightPlanMsgData>();
            data.GameTime = TimeSyncSystem.UniversalTime;
            data.VesselId = vesselId;
            data.Maneuvers = plan;
            SendMessage(data);
        }
    }
}
