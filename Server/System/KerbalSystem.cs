using Server.Diagnostics;
using LmpCommon.Message.Data.Kerbal;
using LmpCommon.Message.Server;
using Server.Agency;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Properties;
using Server.Server;
using Server.Settings.Structures;
using System;
using System.IO;
using System.Linq;
using System.Text;

namespace Server.System
{
    public class KerbalSystem
    {
        public static string KerbalsPath => Path.Combine(ServerContext.UniverseDirectory, "Kerbals");

        public static void GenerateDefaultKerbals()
        {
            FileHandler.CreateFile(Path.Combine(KerbalsPath, "Jebediah Kerman.txt"), Resources.Jebediah_Kerman);
            FileHandler.CreateFile(Path.Combine(KerbalsPath, "Bill Kerman.txt"), Resources.Bill_Kerman);
            FileHandler.CreateFile(Path.Combine(KerbalsPath, "Bob Kerman.txt"), Resources.Bob_Kerman);
            FileHandler.CreateFile(Path.Combine(KerbalsPath, "Valentina Kerman.txt"), Resources.Valentina_Kerman);
        }

        public static void HandleKerbalProto(ClientStructure client, KerbalProtoMsgData data)
        {
            PlaytestDiagnostics.Write("kerbal.proto", () => $"{PlaytestDiagnostics.Client(client)} route={(GeneralSettings.SettingsStore.AgencyKerbalsPerAgency && client.AgencyId != global::System.Guid.Empty ? "agency" : "global")}");
            if (GeneralSettings.SettingsStore.AgencyKerbalsPerAgency && client.AgencyId != global::System.Guid.Empty)
            {
                var text = Encoding.UTF8.GetString(data.Kerbal.KerbalData, 0, data.Kerbal.NumBytes);
                if (AgencyKerbalStore.IsForeign(client.AgencyId, data.Kerbal.KerbalName, text)) return;
                if (AgencyKerbalStore.IsOwnTakenForForeign(client.AgencyId, data.Kerbal.KerbalName, text))
                {
                    text = AgencyKerbalStore.AsCrew(text);
                    data.Kerbal = ToKerbalInfo(data.Kerbal.KerbalName, text);
                }

                // Write into the agency's private kerbal folder. The others only
                // learn who sits in the craft they see, so recruits, promotions
                // and deaths don't cross over.
                var dir = AgencyKerbalStore.KerbalsPath(client.AgencyId);
                if (!FileHandler.FolderExists(dir))
                    FileHandler.FolderCreate(dir);

                var path = AgencyKerbalStore.KerbalPath(client.AgencyId, data.Kerbal.KerbalName);
                MissionWatcher.KerbalChanged(client, data.Kerbal.KerbalName, FileHandler.FileExists(path) ? FileHandler.ReadFileText(path) : "", text);
                FileHandler.WriteToFile(path, data.Kerbal.KerbalData, data.Kerbal.NumBytes);
                LunaLog.Debug($"[Agency] Saved kerbal '{data.Kerbal.KerbalName}' for agency {client.AgencyId} (from {client.PlayerName})");

                MessageQueuer.RelayMessageToAgency<KerbalSrvMsg>(client, client.AgencyId, data);
                ShowToOtherAgencies(client.AgencyId, data.Kerbal.KerbalName, text);
                return;
            }

            LunaLog.Debug($"Saving kerbal {data.Kerbal.KerbalName} from {client.PlayerName}");
            var globalPath = Path.Combine(KerbalsPath, $"{data.Kerbal.KerbalName}.txt");
            MissionWatcher.KerbalChanged(client, data.Kerbal.KerbalName, FileHandler.FileExists(globalPath) ? FileHandler.ReadFileText(globalPath) : "",
                Encoding.UTF8.GetString(data.Kerbal.KerbalData, 0, data.Kerbal.NumBytes));
            FileHandler.WriteToFile(globalPath, data.Kerbal.KerbalData, data.Kerbal.NumBytes);

            MessageQueuer.RelayMessage<KerbalSrvMsg>(client, data);
        }

        private static void ShowToOtherAgencies(Guid agencyId, string kerbalName, string kerbalText)
        {
            var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<KerbalProtoMsgData>();
            msgData.Kerbal = ToKerbalInfo(kerbalName, AgencyKerbalStore.AsForeign(kerbalText));
            foreach (var other in ClientRetriever.GetAuthenticatedClients().Where(c => c.AgencyId != agencyId && AgencyKerbalStore.CanSee(c.AgencyId, kerbalName)))
                MessageQueuer.SendToClient<KerbalSrvMsg>(other, msgData);
        }

        private static KerbalInfo ToKerbalInfo(string name, string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            return new KerbalInfo { KerbalName = name, KerbalData = bytes, NumBytes = bytes.Length };
        }

        public static void HandleKerbalsRequest(ClientStructure client)
        {
            string[] kerbalFiles;
            var foreign = Enumerable.Empty<KerbalInfo>();

            if (GeneralSettings.SettingsStore.AgencyKerbalsPerAgency && client.AgencyId != global::System.Guid.Empty)
            {
                // Only absent legacy rosters receive defaults, and only before the
                // migration marker exists; afterwards an absent roster is initialised
                // as a new agency. New agencies already have an initialized roster,
                // which may intentionally be empty.
                AgencyKerbalStore.EnsureDefaultRoster(client.AgencyId);
                kerbalFiles = FileHandler.GetFilesInPath(AgencyKerbalStore.KerbalsPath(client.AgencyId));
                foreign = AgencyKerbalStore.KerbalsOfOthers(client.AgencyId).Select(k => ToKerbalInfo(k.Name, k.Text));
                LunaLog.Debug($"[Agency] Sending {client.PlayerName} {kerbalFiles.Length} kerbals from agency {client.AgencyId}");
            }
            else
            {
                kerbalFiles = FileHandler.GetFilesInPath(KerbalsPath);
                LunaLog.Debug($"Sending {client.PlayerName} {kerbalFiles.Length} kerbals...");
            }

            var kerbalsData = kerbalFiles.Select(k =>
            {
                var kerbalData = FileHandler.ReadFile(k);
                return new KerbalInfo
                {
                    KerbalData = kerbalData,
                    NumBytes = kerbalData.Length,
                    KerbalName = Path.GetFileNameWithoutExtension(k)
                };
            });

            var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<KerbalReplyMsgData>();
            msgData.Kerbals = kerbalsData.Concat(foreign).ToArray();
            msgData.KerbalsCount = msgData.Kerbals.Length;
            PlaytestDiagnostics.Write("kerbal.roster", () => $"{PlaytestDiagnostics.Client(client)} route={(GeneralSettings.SettingsStore.AgencyKerbalsPerAgency && client.AgencyId != global::System.Guid.Empty ? "agency" : "global")} count={msgData.KerbalsCount}");

            MessageQueuer.SendToClient<KerbalSrvMsg>(client, msgData);
        }

        public static void HandleKerbalRemove(ClientStructure client, KerbalRemoveMsgData message)
        {
            PlaytestDiagnostics.Write("kerbal.remove", () => $"{PlaytestDiagnostics.Client(client)} route={(GeneralSettings.SettingsStore.AgencyKerbalsPerAgency && client.AgencyId != global::System.Guid.Empty ? "agency" : "global")}");
            var kerbalToRemove = message.KerbalName;

            if (GeneralSettings.SettingsStore.AgencyKerbalsPerAgency && client.AgencyId != global::System.Guid.Empty)
            {
                LunaLog.Debug($"[Agency] Removing kerbal {kerbalToRemove} from agency {client.AgencyId} (by {client.PlayerName})");
                FileHandler.FileDelete(AgencyKerbalStore.KerbalPath(client.AgencyId, kerbalToRemove));
                MessageQueuer.RelayMessageToAgency<KerbalSrvMsg>(client, client.AgencyId, message);
                return;
            }

            LunaLog.Debug($"Removing kerbal {kerbalToRemove} from {client.PlayerName}");
            FileHandler.FileDelete(Path.Combine(KerbalsPath, $"{kerbalToRemove}.txt"));
            MessageQueuer.RelayMessage<KerbalSrvMsg>(client, message);
        }
    }
}
