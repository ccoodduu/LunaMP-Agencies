using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpCommon.Message.Data.Aboard;
using LmpCommon.Message.Interface;
using System.Collections.Concurrent;

namespace LmpClient.Systems.Aboard
{
    public class AboardMessageHandler : SubSystem<AboardSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            switch (msg.Data)
            {
                case AboardStateMsgData state:
                    System.PlayerMoved(state);
                    break;
                case AboardHatchMsgData hatch:
                    System.HatchWasMoved(hatch);
                    break;
                case AboardMemoryMsgData memory:
                    System.Remember(memory);
                    break;
                case AboardControlRequestMsgData request:
                    System.ControlWasRequested(request.VesselId, request.PlayerName);
                    break;
                case AboardControlAnswerMsgData _:
                    LunaScreenMsg.PostScreenMessage("The pilot keeps the controls.", 5f, ScreenMessageStyle.UPPER_CENTER);
                    break;
            }
        }
    }
}
