using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Network;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Voice;
using LmpCommon.Message.Interface;

namespace LmpClient.Systems.Voice
{
    public class VoiceMessageSender : SubSystem<VoiceSystem>, IMessageSender
    {
        public void SendMessage(IMessageData msg)
        {
            NetworkSender.QueueOutgoingMessage(MessageFactory.CreateNew<VoiceCliMsg>(msg));
        }

        public void SendState(bool takesPart, bool onlyMyAgency)
        {
            var state = NetworkMain.CliMsgFactory.CreateNewMessageData<VoiceStateMsgData>();
            state.TakesPart = takesPart;
            state.OnlyMyAgency = onlyMyAgency;
            SendMessage(state);
        }

        public void SendSound(ushort number, bool speechBegins, bool onlyMyAgency, byte[][] frames)
        {
            var sound = NetworkMain.CliMsgFactory.CreateNewMessageData<VoiceSoundMsgData>();
            sound.PlayerName = string.Empty;
            sound.Number = number;
            sound.SpeechBegins = speechBegins;
            sound.OnlyMyAgency = onlyMyAgency;
            sound.Frames = frames;
            SendMessage(sound);
        }
    }
}
