using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Network;
using LmpCommon.Markers;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Marker;
using LmpCommon.Message.Interface;
using System;

namespace LmpClient.Systems.Markers
{
    public class MarkerMessageSender : SubSystem<MarkerSystem>, IMessageSender
    {
        public void SendMessage(IMessageData msg)
        {
            NetworkSender.QueueOutgoingMessage(MessageFactory.CreateNew<MarkerCliMsg>(msg));
        }

        public void SendRequest() => SendMessage(NetworkMain.CliMsgFactory.CreateNewMessageData<MarkerRequestMsgData>());

        public void SendSet(SharedMarker marker)
        {
            var data = NetworkMain.CliMsgFactory.CreateNewMessageData<MarkerSetMsgData>();
            data.Marker = marker;
            SendMessage(data);
        }

        public void SendRemove(Guid id)
        {
            var data = NetworkMain.CliMsgFactory.CreateNewMessageData<MarkerRemoveMsgData>();
            data.MarkerId = id;
            SendMessage(data);
        }
    }
}
