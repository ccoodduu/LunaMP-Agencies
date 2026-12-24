using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Network;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Lock;
using LmpCommon.Message.Interface;

namespace LmpClient.Systems.Lock
{
    public class LockMessageSender : SubSystem<LockSystem>, IMessageSender
    {
        /// <summary>
        /// At once and not in a task: tasks do not run while KSP loads a scene, and two of them can overtake each other
        /// </summary>
        public void SendMessage(IMessageData msg) => NetworkSender.QueueOutgoingMessage(MessageFactory.CreateNew<LockCliMsg>(msg));

        public void SendLocksRequest()
        {
            TaskFactory.StartNew(() => NetworkSender.QueueOutgoingMessage(NetworkMain.CliMsgFactory.CreateNew<LockCliMsg, LockListRequestMsgData>()));
        }
    }
}