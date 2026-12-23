using LmpCommon.Message.Data.Quicksave;
using LmpCommon.Message.Interface;
using Server.Client;
using Server.Message.Base;
using Server.System;

namespace Server.Message
{
    public class QuicksaveMsgReader : ReaderBase
    {
        public override void HandleMessage(ClientStructure client, IClientMessageBase message)
        {
            switch ((QuicksaveBaseMsgData)message.Data)
            {
                case QuicksaveRequestMsgData request:
                    QuicksaveSystem.HandleRequest(client, request);
                    break;
                case QuicksavePlaceMsgData place:
                    QuicksaveSystem.HandlePlace(client, place);
                    break;
            }
        }
    }
}
