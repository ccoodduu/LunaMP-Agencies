using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Network;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Quicksave;
using LmpCommon.Message.Interface;
using LmpCommon.Quicksave;

namespace LmpClient.Systems.Quicksave
{
    public class QuicksaveMessageSender : SubSystem<QuicksaveSystem>, IMessageSender
    {
        public void SendMessage(IMessageData msg)
        {
            NetworkSender.QueueOutgoingMessage(MessageFactory.CreateNew<QuicksaveCliMsg>(msg));
        }

        public void SendRequest(QuicksaveAction action, int id = 0, string craft = "")
        {
            var request = NetworkMain.CliMsgFactory.CreateNewMessageData<QuicksaveRequestMsgData>();
            request.Action = action;
            request.Id = id;
            request.Craft = craft;
            SendMessage(request);
        }

        public void SendPlace(int id, double time, PlayerPlace place)
        {
            var data = NetworkMain.CliMsgFactory.CreateNewMessageData<QuicksavePlaceMsgData>();
            data.Id = id;
            data.Time = time;
            data.Place = place;
            SendMessage(data);
        }
    }
}
