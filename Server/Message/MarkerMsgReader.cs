using LmpCommon.Message.Data.Marker;
using LmpCommon.Message.Interface;
using Server.Client;
using Server.Message.Base;
using Server.System;

namespace Server.Message
{
    public class MarkerMsgReader : ReaderBase
    {
        public override void HandleMessage(ClientStructure client, IClientMessageBase message)
        {
            switch (message.Data)
            {
                case MarkerRequestMsgData _:
                    MarkerSystem.Requested(client);
                    break;
                case MarkerSetMsgData set:
                    MarkerSystem.Set(client, set.Marker);
                    break;
                case MarkerRemoveMsgData remove:
                    MarkerSystem.Remove(client, remove.MarkerId);
                    break;
            }
        }
    }
}
