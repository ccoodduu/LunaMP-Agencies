using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpCommon.Message.Data.Voice;
using LmpCommon.Message.Interface;
using System.Collections.Concurrent;

namespace LmpClient.Systems.Voice
{
    public class VoiceMessageHandler : SubSystem<VoiceSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (msg.Data is VoiceSoundMsgData sound && sound.PlayerName != null && sound.Frames.Length > 0) System.Hear(sound);
        }
    }
}
