using System;
using System.Collections.Concurrent;
using System.Linq;
using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Localization;
using LmpClient.Network;
using LmpClient.Systems.AgenciesUpdate;
using LmpClient.Systems.Mod;
using LmpClient.Systems.TimeSync;
using LmpClient.Windows.Mod;
using LmpCommon.Agency;
using LmpCommon.Connection;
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
                    var missing = DlcRules.Titles(ServerDlcs.Join(data.Dlcs), LocalizationContainer.ModWindowText.And);
                    if (missing != "")
                    {
                        ModSystem.Singleton.MissingExpansions.Add(missing);
                        ModWindow.Singleton.Display = true;
                        NetworkConnection.Disconnect(string.Format(LocalizationContainer.ModWindowText.DlcIsMissing, missing));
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
                            var text = LocalizationContainer.ModWindowText;
                            NetworkConnection.Disconnect(string.Format(problems.Count > 5 ? text.DoNotFitAndMore : text.DoNotFit,
                                string.Join(". ", problems.Take(5).ToArray()), problems.Count - 5));
                        }
                    }
                    else
                    {
                        LunaLog.Log("[LMP]: Handshake successful");
                        MainSystem.NetworkState = ClientState.Handshaked;
                    }
                    break;
                case HandshakeReply.AgenciesBuildMismatch:
                    var update = LocalizationContainer.UpdateWindowText;
                    if (data.ServerAgenciesBuild > 0)
                        data.Reason = string.Format(data.ServerAgenciesBuild > AgenciesBuild.Number ? update.ServerIsNewer : update.ServerIsOlder,
                            data.ServerAgenciesBuild, AgenciesBuild.Number, AgenciesBuild.ReleasesPage);
                    // This runs on a network worker thread: only enqueue, the main thread does the Unity work.
                    AgenciesUpdateClient.QueueServerMismatch(data.ServerAgenciesBuild, data.Reason);
                    goto default;
                default:
                    var disconnectReason = ConnectionProblems.Handshake + data.Reason;
                    LunaLog.Log(disconnectReason);
                    NetworkConnection.Disconnect(disconnectReason);
                    break;
            }
        }

        #endregion
    }
}
