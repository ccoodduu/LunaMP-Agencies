using LmpCommon.Message.Data.Report;
using LmpCommon.Message.Server;
using LmpCommon.Report;
using Server.Agency;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;

namespace Server.Reports
{
    /// <summary>
    /// Asks all games for their part of a report, and passes it on to the player who wants the report or writes the file here.
    /// See docs/design/report.md
    /// </summary>
    public static class ReportSystem
    {
        private class Report
        {
            public int Id;

            /// <summary>
            /// Null for the host
            /// </summary>
            public ClientStructure Asker;
            public string AskedBy, Text;
            public bool StaysHere, LeavesOutChat;
            public ReportInbox Inbox;
        }

        private static readonly object ReportLock = new object();
        private static Report _open;
        private static int _count;
        private static readonly ReportLimit Limit = new ReportLimit();

        /// <summary>
        /// Somebody does not want chat in reports. Until the server ends, because the log of this run has it until then.
        /// </summary>
        private static volatile bool _withoutChat;

        private static string Folder => Path.Combine(ServerContext.DataDirectory, "Reports");
        private static double Now => ServerContext.ServerClock.Elapsed.TotalSeconds;

        public static void LeaveOutChat(ClientStructure client)
        {
            if (!_withoutChat) LunaLog.Normal($"No report contains chat until the server ends, because {client.PlayerName} does not want it");
            _withoutChat = true;
        }

        public static void Begin(ClientStructure asker, string text)
        {
            lock (ReportLock)
            {
                var wait = Limit.SecondsToWait(Now);
                if (_open != null || wait > 0)
                {
                    var refused = ServerContext.ServerMessageFactory.CreateNewMessageData<ReportRefusedMsgData>();
                    refused.Seconds = _open != null ? 0 : (int)Math.Ceiling(wait);
                    MessageQueuer.SendToClient<ReportSrvMsg>(asker, refused);
                    return;
                }

                Limit.Begins(Now);
                Open(asker, text);
            }
        }

        /// <summary>
        /// From the console and the website
        /// </summary>
        /// <returns>The file, or null when another report is being made</returns>
        public static string BeginByHost(string text)
        {
            lock (ReportLock) return _open == null ? Open(null, text) : null;
        }

        private static string Open(ClientStructure asker, string text)
        {
            // The logs name craft that the game hides from the player who asks.
            var staysHere = asker == null || AgencyVisibilityStore.Enabled;
            var clients = ClientRetriever.GetAuthenticatedClients().Where(c => staysHere || c != asker).ToArray();
            var report = _open = new Report
            {
                Id = ++_count, Asker = asker, AskedBy = asker?.PlayerName ?? "", Text = text, StaysHere = staysHere, LeavesOutChat = _withoutChat,
                Inbox = new ReportInbox(clients.Select(c => c.PlayerName).Append(ReportInbox.Server), Now, staysHere)
            };
            LunaLog.Normal($"Report {report.Id} of a problem, asked for by {(asker == null ? "the host" : asker.PlayerName)}");

            foreach (var client in asker == null || clients.Contains(asker) ? clients : clients.Append(asker))
            {
                var request = ServerContext.ServerMessageFactory.CreateNewMessageData<ReportRequestMsgData>();
                request.ReportId = report.Id;
                request.AskedBy = report.AskedBy;
                request.LeaveOutChat = report.LeavesOutChat;
                request.StaysOnServer = staysHere;
                request.Players = clients.Select(c => c.PlayerName).ToArray();
                request.ServerTime = DateTime.UtcNow.Ticks;
                MessageQueuer.SendToClient<ReportSrvMsg>(client, request);
            }

            var file = ReportFile.Name(DateTime.Now);
            _ = Task.Run(() => AddOwnPartAsync(report));
            _ = Task.Run(() => WaitAsync(report, file));
            return Path.Combine(Folder, file);
        }

        private static async Task AddOwnPartAsync(Report report)
        {
            byte[] part = null;
            try
            {
                part = ServerReportPart.Make(report.LeavesOutChat);
            }
            catch (Exception e)
            {
                LunaLog.Error($"Report {report.Id}: the part of the server failed: {e}");
            }

            if (part == null) lock (ReportLock) End(report, ReportInbox.Server, ReportPartState.Failed);
            else
            {
                var number = 0;
                foreach (var piece in ReportInbox.Split(part))
                {
                    lock (ReportLock) if (!Take(report, ReportInbox.Server, number++, ReportInbox.PiecesOf(part), piece)) return;
                    if (!report.StaysHere) await Task.Delay(ReportRules.PieceMs);
                }
            }
        }

        public static void PartReceived(ClientStructure client, ReportPartMsgData part)
        {
            lock (ReportLock)
            {
                if (_open == null || _open.Id != part.ReportId) return;
                if (part.State == ReportPartState.Coming) Take(_open, client.PlayerName, part.Number, part.Count, part.Piece);
                else End(_open, client.PlayerName, part.State == ReportPartState.Declined ? ReportPartState.Declined : ReportPartState.Failed);
            }
        }

        public static void Leave(ClientStructure client)
        {
            lock (ReportLock)
            {
                if (_open == null) return;
                if (_open.Asker == client && !_open.StaysHere) _open = null;
                else End(_open, client.PlayerName, ReportPartState.Gone);
            }
        }

        private static bool Take(Report report, string owner, int number, int count, byte[] piece)
        {
            if (report != _open || !report.Inbox.Take(owner, number, count, piece, Now)) return false;
            if (!report.StaysHere) PassOn(report, owner, ReportPartState.Coming, number, count, piece);
            return true;
        }

        private static void End(Report report, string owner, ReportPartState state)
        {
            if (report == _open && report.Inbox.End(owner, state) && !report.StaysHere) PassOn(report, owner, state, 0, 0, Array.Empty<byte>());
        }

        private static void PassOn(Report report, string owner, ReportPartState state, int number, int count, byte[] piece)
        {
            var part = ServerContext.ServerMessageFactory.CreateNewMessageData<ReportPartMsgData>();
            part.ReportId = report.Id;
            part.Owner = owner;
            part.State = state;
            part.Number = number;
            part.Count = count;
            part.Piece = piece;
            MessageQueuer.SendToClient<ReportSrvMsg>(report.Asker, part);
        }

        private static async Task WaitAsync(Report report, string file)
        {
            while (true)
            {
                await Task.Delay(250);
                lock (ReportLock)
                {
                    if (report != _open) return;
                    if (!report.Inbox.IsOver(Now)) continue;
                    _open = null;
                }

                if (report.StaysHere) Write(report, file);
                return;
            }
        }

        private static void Write(Report report, string file)
        {
            var unfinished = Path.Combine(Folder, "unfinished.tmp");
            try
            {
                Directory.CreateDirectory(Folder);
                using (var zip = new ZipArchive(new FileStream(unfinished, FileMode.Create), ZipArchiveMode.Create))
                    foreach (var (name, content) in ReportFile.Bind(report.Inbox, report.AskedBy, report.Text))
                    {
                        using var entry = zip.CreateEntry(name, CompressionLevel.Fastest).Open();
                        entry.Write(content);
                    }

                File.Move(unfinished, Path.Combine(Folder, file), true);
                ReportFile.KeepNewest(Folder, ReportRules.FilesOnServer);
                LunaLog.Normal($"Report {report.Id} is ready: {Path.Combine(Folder, file)}");
            }
            catch (Exception e)
            {
                LunaLog.Error($"Report {report.Id} could not be written: {e.Message}");
                file = "";
                if (File.Exists(unfinished)) File.Delete(unfinished);
            }

            if (report.Asker == null) return;
            var stored = ServerContext.ServerMessageFactory.CreateNewMessageData<ReportStoredMsgData>();
            stored.ReportId = report.Id;
            stored.File = file;
            MessageQueuer.SendToClient<ReportSrvMsg>(report.Asker, stored);
        }
    }
}
