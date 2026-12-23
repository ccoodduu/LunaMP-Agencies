using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpCommon.Message.Data.Quicksave;
using LmpCommon.Message.Interface;
using System.Collections.Concurrent;

namespace LmpClient.Systems.Quicksave
{
    public class QuicksaveMessageHandler : SubSystem<QuicksaveSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            switch (msg.Data)
            {
                case QuicksaveStateMsgData state:
                    System.StateChanged(state.Info);
                    break;
                case QuicksaveCaptureMsgData capture:
                    System.CaptureAt(capture.Id, capture.Time);
                    break;
                case QuicksavePlaceMsgData place:
                    System.ReturnTo(place.Place);
                    break;
            }
        }
    }
}
