using Server.Diagnostics;
using LmpCommon.Agency;
using LmpCommon.Dlc;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Handshake;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Context;
using Server.Server;
using Server.Settings.Structures;

namespace Server.System
{
    public class HandshakeSystemSender
    {
        public static void SendHandshakeReply(ClientStructure client, HandshakeReply enumResponse, string reason)
        {
            PlaytestDiagnostics.Write("handshake.reply", () => $"{PlaytestDiagnostics.Client(client)} outcome={enumResponse}");
            var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<HandshakeReplyMsgData>();
            msgData.Response = enumResponse;
            msgData.Reason = reason;
            msgData.ServerAgenciesBuild = AgenciesBuild.Number;
            msgData.AgencyIdentityProtocol = enumResponse == HandshakeReply.HandshookSuccessfully ? client.AgencyIdentityProtocol : 0;

            if (enumResponse == HandshakeReply.HandshookSuccessfully)
            {
                msgData.ModControl = GeneralSettings.SettingsStore.ModControl;
                msgData.ServerStartTime = TimeContext.StartTime.Ticks;
                msgData.Dlcs = Dlcs();

                if (GeneralSettings.SettingsStore.ModControl)
                {
                    msgData.ModFileData = FileHandler.ReadFileText(ServerContext.ModFilePath);
                }
            }

            MessageQueuer.SendToClient<HandshakeSrvMsg>(client, msgData);
        }

        private static KspDlc Dlcs()
        {
            var settings = GeneralSettings.SettingsStore;
            return (settings.DlcMakingHistory ? KspDlc.MakingHistory : KspDlc.None)
                   | (settings.DlcBreakingGround ? KspDlc.BreakingGround : KspDlc.None)
                   | (settings.ModControl ? DlcRules.FromFolders(ModFileSystem.ModControl?.RequiredExpansions) : KspDlc.None);
        }
    }
}
