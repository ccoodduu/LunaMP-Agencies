using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpCommon.Message.Data.Marker;
using LmpCommon.Message.Interface;
using System.Collections.Concurrent;

namespace LmpClient.Systems.Markers
{
    public class MarkerMessageHandler : SubSystem<MarkerSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (msg.Data is MarkerListMsgData list) System.Received(list.Markers);
        }
    }
}
