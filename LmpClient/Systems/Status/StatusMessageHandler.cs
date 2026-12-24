using System;
using System.Collections.Concurrent;
using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpCommon;
using LmpCommon.Enums;
using LmpCommon.Message.Data.PlayerStatus;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Types;

namespace LmpClient.Systems.Status
{
    public class StatusMessageHandler : SubSystem<StatusSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (!(msg.Data is PlayerStatusBaseMsgData msgData)) return;

            switch (msgData.PlayerStatusMessageType)
            {
                case PlayerStatusMessageType.Reply:
                    HandlePlayerStatusReply(msgData);
                    break;
                case PlayerStatusMessageType.Set:
                    var msgStatusData = (PlayerStatusSetMsgData)msgData;
                    AddNewPlayerStatus(msgStatusData.PlayerStatus);
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        private static void HandlePlayerStatusReply(IMessageData messageData)
        {
            var msg = (PlayerStatusReplyMsgData)messageData;

            for (var i = 0; i < msg.PlayerStatusCount; i++)
            {
                AddNewPlayerStatus(msg.PlayerStatus[i]);
            }

            MainSystem.NetworkState = ClientState.PlayersSynced;
        }

        private static void AddNewPlayerStatus(PlayerStatusInfo info)
        {
            var status = System.PlayerStatusList.GetOrAdd(info.PlayerName, name => new PlayerStatus { PlayerName = name });
            status.VesselText = info.VesselText;
            status.StatusText = info.StatusText;
            status.Building = info.Building;
        }
    }
}