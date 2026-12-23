using System;
using System.Collections.Concurrent;
using System.Linq;
using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Network;
using LmpClient.Systems.AgenciesUpdate;
using LmpClient.Systems.Mod;
using LmpClient.Systems.TimeSync;
using LmpClient.Windows.Mod;
using LmpCommon.Agency;
using LmpCommon.Dlc;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Handshake;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Types;
using LmpCommon.ModFile;

namespace LmpClient.Systems.Handshake
{
    public class HandshakeMessageHandler : SubSystem<HandshakeSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (!(msg.Data is HandshakeBaseMsgData msgData)) return;

            switch (msgData.HandshakeMessageType)
            {
                case HandshakeMessageType.Reply:
                    HandleHandshakeReplyReceivedMessage((HandshakeReplyMsgData)msgData);
                    break;
                case HandshakeMessageType.ModsRequest:
                    System.ModsRequested = true;
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        #region Private

        public void HandleHandshakeReplyReceivedMessage(HandshakeReplyMsgData data)
        {
            TimeSyncSystem.ServerStartTime = data.ServerStartTime;
            LmpClient.Systems.Agency.AgencyIdentityClient.Negotiate(data.Response == HandshakeReply.HandshookSuccessfully ? data.AgencyIdentityProtocol : 0);

            switch (data.Response)
            {
                case HandshakeReply.HandshookSuccessfully:
                    ModSystem.Singleton.Clear();
                    ModSystem.Singleton.ModControl = data.ModControl;
                    var missing = DlcRules.Titles(ServerDlcs.Join(data.Dlcs));
                    if (missing != "")
                    {
                        ModSystem.Singleton.MissingExpansions.Add(missing);
                        ModWindow.Singleton.Display = true;
                        NetworkConnection.Disconnect($"This server plays with {missing}, which is not installed here");
                        break;
                    }

                    if (ModSystem.Singleton.ModControl)
                    {
                        if (ModSystem.Singleton.ModFileHandler.ParseModFile(ModFileParser.ReadModFileFromString(data.ModFileData)))
                        {
                            LunaLog.Log("[LMP]: Handshake successful");
                            MainSystem.NetworkState = ClientState.Handshaked;
                        }
                        else
                        {
                            LunaLog.LogError("[LMP]: Failed to pass mod validation");
                            var problems = ModSystem.Singleton.Problems;
                            NetworkConnection.Disconnect($"Your mods do not fit this server. {string.Join(". ", problems.Take(5).ToArray())}" +
                                                         (problems.Count > 5 ? $" and {problems.Count - 5} more, see the list" : ""));
                        }
                    }
                    else
                    {
                        LunaLog.Log("[LMP]: Handshake successful");
                        MainSystem.NetworkState = ClientState.Handshaked;
                    }
                    break;
                case HandshakeReply.AgenciesBuildMismatch:
                    // This runs on a network worker thread: only enqueue, the main thread does the Unity work.
                    AgenciesUpdateClient.QueueServerMismatch(data.ServerAgenciesBuild, data.Reason);
                    goto default;
                default:
                    var disconnectReason = $"Handshake failure: {data.Reason}";
                    LunaLog.Log(disconnectReason);
                    NetworkConnection.Disconnect(disconnectReason);
                    break;
            }
        }

        #endregion
    }
}
