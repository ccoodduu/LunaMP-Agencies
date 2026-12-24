using LmpCommon.Message.Data.Voice;
using LmpCommon.Message.Interface;
using Server.Client;
using Server.Message.Base;
using Server.System;

namespace Server.Message
{
    public class VoiceMsgReader : ReaderBase
    {
        public override void HandleMessage(ClientStructure client, IClientMessageBase message)
        {
            switch (message.Data)
            {
                case VoiceStateMsgData state:
                    VoiceSystem.SetState(client, state);
                    message.Recycle();
                    break;
                case VoiceSoundMsgData sound:
                    VoiceSystem.PassOn(client, sound);
                    break;
            }
        }
    }
}
