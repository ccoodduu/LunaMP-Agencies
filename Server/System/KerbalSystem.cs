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
using Server.System.Vessel;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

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
                if (AgencyKerbalStore.IsForeign(client.AgencyId, data.Kerbal.KerbalName, text))
                {
                    _ = TellOwnerAsync(data.Kerbal.KerbalName, text);
                    return;
                }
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
                MissionWatcher.KerbalChanged(client, data.Kerbal.KerbalName, path, text);
                FileHandler.WriteToFile(path, data.Kerbal.KerbalData, data.Kerbal.NumBytes);
                LunaLog.Debug($"[Agency] Saved kerbal '{data.Kerbal.KerbalName}' for agency {client.AgencyId} (from {client.PlayerName})");

                MessageQueuer.RelayMessageToAgency<KerbalSrvMsg>(client, client.AgencyId, data);
                ShowToOtherAgencies(client.AgencyId, data.Kerbal.KerbalName, text);
                return;
            }

            LunaLog.Debug($"Saving kerbal {data.Kerbal.KerbalName} from {client.PlayerName}");
            var globalPath = Path.Combine(KerbalsPath, $"{data.Kerbal.KerbalName}.txt");
            MissionWatcher.KerbalChanged(client, data.Kerbal.KerbalName, globalPath, Encoding.UTF8.GetString(data.Kerbal.KerbalData, 0, data.Kerbal.NumBytes));
            FileHandler.WriteToFile(globalPath, data.Kerbal.KerbalData, data.Kerbal.NumBytes);

            MessageQueuer.RelayMessage<KerbalSrvMsg>(client, data);
        }

        private const int SecondsToWaitForRemoval = 10;
        private static readonly ConcurrentDictionary<string, string> NewestReports = new ConcurrentDictionary<string, string>();

        /// <summary>
        /// Another agency recovered or lost the craft that the kerbal was in. A client may also be wrong about a kerbal that it only sees, so
        /// this counts only when the craft is gone. Its removal comes on another channel and can arrive later than the kerbal. KSP also
        /// reports two states right after each other: the crew of a terminated craft is available and then missing. The last one counts.
        /// </summary>
        private static async Task TellOwnerAsync(string kerbalName, string report)
        {
            NewestReports[kerbalName] = report;
            if (AgencyKerbalStore.State(report) == "Assigned") return;
            try
            {
                for (var seconds = 0; seconds == 0 || CrewOfAllVessels().Contains(kerbalName); seconds++)
                {
                    if (seconds == SecondsToWaitForRemoval) return;
                    await Task.Delay(1000);
                    if (!ReferenceEquals(NewestReports[kerbalName], report)) return;
                }
                if (AgencyKerbalStore.TakeReport(kerbalName, report, out var owner, out var text)) SendKerbal(owner, kerbalName, text);
            }
            catch (Exception e) { LunaLog.Error($"Could not save what happened to {kerbalName} in the craft of another agency: {e.Message}"); }
        }

        private static HashSet<string> CrewOfAllVessels() => VesselStoreSystem.CurrentVessels.Values.SelectMany(vessel => vessel.GetCrew()).ToHashSet();

        private static readonly Regex AssignedState = new Regex(@"^(\s*state = )Assigned", RegexOptions.Multiline);

        /// <summary>
        /// Makes kerbals available that are in no vessel, although they are assigned to one, and whose lock nobody has. Without names it
        /// looks at all kerbals. A client cannot decide this, because it may miss a vessel.
        /// </summary>
        public static void BringLostCrewHome(ICollection<string> kerbals = null)
        {
            if (kerbals?.Count == 0) return;

            var aboard = CrewOfAllVessels();
            var rosters = GeneralSettings.SettingsStore.AgencyKerbalsPerAgency
                ? AgencyStore.Agencies.Keys.Select(id => (Agency: id, Path: AgencyKerbalStore.KerbalsPath(id)))
                : new[] { (Agency: Guid.Empty, Path: KerbalsPath) };

            foreach (var (agency, path) in rosters.Where(roster => FileHandler.FolderExists(roster.Path)).ToArray())
            foreach (var file in FileHandler.GetFilesInPath(path))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                if (kerbals?.Contains(name) == false || aboard.Contains(name) || LockSystem.LockQuery.KerbalLockExists(name)) continue;

                try { BringHome(agency, name, file); }
                catch (Exception e) { LunaLog.Error($"Could not look whether {name} is lost: {e.Message}"); }
            }
        }

        /// <summary>
        /// For a player who left. The last vessel of that player can still wait to be stored.
        /// </summary>
        public static async Task BringLostCrewHomeAsync(string playerName, ICollection<string> kerbals)
        {
            await VesselDataUpdater.ReceivedAreStoredAsync();
            try { BringLostCrewHome(kerbals); }
            catch (Exception e) { LunaLog.Error($"Could not look for the crew that {playerName} had: {e.Message}"); }
        }

        private static void BringHome(Guid agency, string name, string file)
        {
            var saved = FileHandler.ReadFileText(file);
            var text = AssignedState.Replace(saved, "$1Available", 1);
            if (text == saved) return;

            FileHandler.WriteToFile(file, text);
            LunaLog.Normal($"{name} was in no vessel any more and is available again");
            SendKerbal(agency, name, text);
        }

        /// <param name="agency">The agency whose roster the kerbal is in, or empty when everybody shares one</param>
        internal static void SendKerbal(Guid agency, string name, string text)
        {
            var message = ServerContext.ServerMessageFactory.CreateNewMessageData<KerbalProtoMsgData>();
            message.Kerbal = ToKerbalInfo(name, text);
            if (agency == Guid.Empty)
            {
                MessageQueuer.SendToAllClients<KerbalSrvMsg>(message);
                return;
            }
            MessageQueuer.SendMessageToAgency<KerbalSrvMsg>(agency, message);
            ShowToOtherAgencies(agency, name, text);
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
