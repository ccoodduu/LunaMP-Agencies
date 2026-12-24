using LmpCommon.Message.Data.Aboard;
using LmpCommon.Message.Interface;
using Server.Client;
using Server.Message.Base;
using Server.System;

namespace Server.Message
{
    public class AboardMsgReader : ReaderBase
    {
        public override void HandleMessage(ClientStructure client, IClientMessageBase message)
        {
            var data = (AboardBaseMsgData)message.Data;
            switch (data)
            {
                case AboardStateMsgData state when state.PlayerName == client.PlayerName:
                    AboardSystem.HandleState(client, state);
                    break;
                case AboardHatchMsgData hatch when hatch.PlayerName == client.PlayerName:
                    AboardSystem.PassOn(client, hatch);
                    break;
                case AboardPropMsgData prop when prop.PlayerName == client.PlayerName:
                    AboardSystem.PassOn(client, prop);
                    break;
                case AboardControlRequestMsgData request when request.PlayerName == client.PlayerName:
                    AboardSystem.HandleControlRequest(client, request);
                    break;
                case AboardOrderMsgData order when order.PlayerName == client.PlayerName:
                    AboardSystem.HandleOrder(client, order);
                    break;
                case AboardRideMsgData ride when ride.PlayerName == client.PlayerName:
                    AboardSystem.HandleRide(client, ride);
                    break;
                case AboardControlAnswerMsgData answer:
                    AboardSystem.HandleControlAnswer(client, answer);
                    break;
            }
        }
    }
}
