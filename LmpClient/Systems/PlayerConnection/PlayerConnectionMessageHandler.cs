using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Localization;
using LmpClient.Systems.Quicksave;
using LmpClient.Systems.Status;
using LmpClient.Systems.Warp;
using LmpCommon.Message.Data.PlayerConnection;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Types;
using System.Collections.Concurrent;

namespace LmpClient.Systems.PlayerConnection
{
    public class PlayerConnectionMessageHandler : SubSystem<PlayerConnectionSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (!(msg.Data is PlayerConnectionBaseMsgData msgData)) return;

            var playerName = msgData.PlayerName;
            switch (msgData.PlayerConnectionMessageType)
            {
                case PlayerConnectionMessageType.Join:
                    Tell(string.Format(LocalizationContainer.ConnectionText.Joined, playerName));
                    break;
                case PlayerConnectionMessageType.Leave:
                    WarpSystem.Singleton.RemovePlayer(playerName);
                    StatusSystem.Singleton.RemovePlayer(playerName);
                    Tell(string.Format(LocalizationContainer.ConnectionText.Left, playerName));
                    break;
            }
        }

        /// <summary>
        /// When everybody goes back to a quicksave, all leave and join again, and the window says for whom they wait.
        /// </summary>
        private static void Tell(string text)
        {
            if (QuicksaveSystem.Singleton.Homecoming.UnderWay || SharedWarp.Enabled && WarpSystem.Singleton.SharedWarp.StandsStill) return;
            LunaScreenMsg.PostScreenMessage(text, 6f, ScreenMessageStyle.UPPER_CENTER);
        }
    }
}
