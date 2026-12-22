using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Network;
using LmpClient.Systems.TimeSync;
using LmpCommon.Eva;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using System;

namespace LmpClient.Systems.VesselEvaSys
{
    public class VesselEvaMessageSender : SubSystem<VesselEvaSystem>, IMessageSender
    {
        public void SendMessage(IMessageData msg)
        {
            NetworkSender.QueueOutgoingMessage(MessageFactory.CreateNew<VesselCliMsg>(msg));
        }

        public void SendLook(Guid vesselId, in EvaLook look)
        {
            var msgData = NetworkMain.CliMsgFactory.CreateNewMessageData<VesselEvaMsgData>();
            msgData.GameTime = TimeSyncSystem.UniversalTime;
            msgData.VesselId = vesselId;
            msgData.Look = look;
            SendMessage(msgData);
        }
    }
}
