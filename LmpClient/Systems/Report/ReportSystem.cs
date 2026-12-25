using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Network;
using LmpClient.Systems.SettingsSys;
using LmpClient.Utilities;
using LmpClient.Windows.Report;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Report;
using LmpCommon.Message.Interface;
using LmpCommon.Report;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using UnityEngine;

namespace LmpClient.Systems.Report
{
    public enum ReportStep
    {
        /// <summary>The player can say what went wrong</summary>
        Asking,

        /// <summary>The same, for the last session, which did not end properly</summary>
        AfterCrash,
        Collecting,
        Ready,
        Failed,
    }

    /// <summary>
    /// A report of a problem: the logs of all games and of the server in one file, see docs/design/report.md. Messages are handled beside the main
    /// loop, and so is everything else that does not need it, because a report is made when something is broken.
    /// </summary>
    public class ReportSystem : MessageSystem<ReportSystem, ReportMessageSender, ReportMessageHandler>
    {
        private const float HoldSeconds = 2;

        /// <summary>
        /// Loading a scene takes some seconds without a frame.
        /// </summary>
        private const double SecondsForMainLoop = 10;
        private const double SecondsForServer = 20;

        /// <summary>
        /// None comes while the window of the game is minimized.
        /// </summary>
        private const double SecondsForPicture = 3;
        private const int FramesForPicture = 30;

        /// <summary>
        /// Neither KSP nor the mods that we know use it.
        /// </summary>
        public static readonly KeyBinding Key = new KeyBinding(KeyCode.F8);

        private static readonly Stopwatch Clock = Stopwatch.StartNew();

        private readonly object _lock = new object();
        private long _lastFrame;
        private float _pressedAt = -1;
        private bool _offered, _whenBack, _withoutWindow;
        private volatile bool _finished;

        /// <summary>
        /// This server knows that the player does not want chat in reports
        /// </summary>
        private bool _saidWithoutChat;
        private readonly ReportNotice _notice = new ReportNotice();
        private float _backSince = -1;

        /// <summary>
        /// The frame from which on the window may cover the screen
        /// </summary>
        private int? _opensAt;

        private string[] _state;
        private byte[] _picture;

        /// <summary>
        /// Another thread waits for the state and the picture
        /// </summary>
        private Moment _wanted;

        /// <summary>
        /// Of the report that this player makes
        /// </summary>
        private int _reportId;
        private int? _refusedFor;

        /// <summary>
        /// The server took too long, so the report is made without it
        /// </summary>
        private bool _isTooLate;
        private bool _staysOnServer;
        private ReportInbox _inbox;
        private double? _serverIsAhead;
        private int _sending;

        private class Moment
        {
            public string[] State;
            public byte[] Picture;
            public readonly ManualResetEvent Described = new ManualResetEvent(false), PictureTaken = new ManualResetEvent(false);
        }

        private static ReportText Text => LocalizationContainer.ReportText;
        private static double Now => Clock.Elapsed.TotalSeconds;
        private static bool IsOnServer => MainSystem.NetworkState >= ClientState.Handshaked;
        private double SecondsWithoutFrame => Now - Interlocked.Read(ref _lastFrame) / 1000.0;

        public override string SystemName { get; } = nameof(ReportSystem);
        protected override bool AlwaysEnabled => true;

        public ReportStep Step { get; private set; }

        /// <summary>
        /// For the player to read, for example why the server refuses
        /// </summary>
        public string Notice { get; private set; } = "";

        /// <summary>
        /// The finished report
        /// </summary>
        public string File { get; private set; }

        /// <summary>
        /// Whose part is not in it, and why
        /// </summary>
        public string[] Missing { get; private set; } = new string[0];

        /// <summary>
        /// Where craft are hidden, the parts of the others are in a file on the server
        /// </summary>
        public bool StaysOnServer => _staysOnServer;

        /// <summary>
        /// Empty when the server could not write it, and null when it did not answer
        /// </summary>
        public string FileOnServer { get; private set; }

        public static string Folder => CommonUtil.CombinePaths(MainSystem.KspPath, "LunaMultiplayer-reports");

        /// <summary>
        /// How far each part is, for the window
        /// </summary>
        public KeyValuePair<string, double>[] Progress
        {
            get
            {
                lock (_lock)
                    return _inbox == null ? new KeyValuePair<string, double>[0]
                        : _inbox.Owners.Select(o => new KeyValuePair<string, double>(o, _inbox.StateOf(o) == ReportPartState.Coming ? _inbox.Progress(o) : 1)).ToArray();
            }
        }

        /// <summary>
        /// In the order in which they come, and also while the game hangs
        /// </summary>
        public override void EnqueueMessage(IServerMessageBase msg)
        {
            try
            {
                MessageHandler.HandleMessage(msg);
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Report: {e}");
            }
            finally
            {
                msg.Recycle();
            }
        }

        #region Main loop

        /// <summary>
        /// Called directly, so that it works when the other systems do not
        /// </summary>
        public void EveryFrame()
        {
            Interlocked.Exchange(ref _lastFrame, (long)(Now * 1000));
            try
            {
                TellAboutChat();
                _notice.EveryFrame();
                FollowKey();
                OfferAfterCrash();
                MakeWhenBack();
                if (_opensAt.HasValue && Time.frameCount >= _opensAt)
                {
                    _opensAt = null;
                    ReportWindow.Singleton.Display = true;
                }

                if (_finished)
                {
                    _finished = false;
                    if (Step == ReportStep.Ready) ReportWindow.Typed = "";
                    if (!_withoutWindow) ReportWindow.Singleton.Display = true;
                }

                var wanted = Interlocked.Exchange(ref _wanted, null);
                if (wanted == null) return;
                wanted.State = ReportState.Describe();
                wanted.Described.Set();
                TakePicture(picture =>
                {
                    wanted.Picture = picture;
                    wanted.PictureTaken.Set();
                });
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Report: {e}");
            }
        }

        /// <summary>
        /// Looks instead of waiting for an event: the state after the handshake can be over before anybody hears of it.
        /// </summary>
        private void TellAboutChat()
        {
            if (!IsOnServer) _saidWithoutChat = false;
            else if (!_saidWithoutChat && SettingsSystem.CurrentSettings.ReportsWithoutChat)
            {
                _saidWithoutChat = true;
                MessageSender.SendWithoutChat();
            }
        }

        private static void TakePicture(Action<byte[]> taken) => MainSystem.Singleton.StartCoroutine(ReportPicture.Take(taken));

        private void FollowKey()
        {
            if (Key.GetKeyDown(true))
            {
                _pressedAt = Time.realtimeSinceStartup;
                if (ReportWindow.Singleton.Display)
                {
                    ReportWindow.Singleton.Display = false;
                    _state = null;
                    _picture = null;
                }
                else Open();
            }
            else if (_pressedAt >= 0 && !Key.GetKey(true))
            {
                _pressedAt = -1;
            }
            else if (_pressedAt >= 0 && Time.realtimeSinceStartup - _pressedAt > HoldSeconds)
            {
                _pressedAt = -1;
                _opensAt = null;
                ReportWindow.Singleton.Display = false;
                if (Step == ReportStep.Collecting) return;
                Make("", true);
                LunaScreenMsg.PostScreenMessage(Text.BeingMade, 10, ScreenMessageStyle.UPPER_CENTER);
            }
        }

        /// <summary>
        /// Remembers how the game looks now, before the window covers it, and asks what went wrong
        /// </summary>
        public void Open()
        {
            if (Step == ReportStep.Collecting)
            {
                ReportWindow.Singleton.Display = true;
                return;
            }

            LunaLog.Log("[LMP]: The player looks at reporting a problem");
            Step = ReportStep.Asking;
            Notice = "";
            _state = ReportState.Describe();
            _picture = null;
            _opensAt = Time.frameCount + FramesForPicture;
            TakePicture(picture =>
            {
                _picture = picture;
                _opensAt = Time.frameCount;
            });
        }

        private void OfferAfterCrash()
        {
            if (_offered || HighLogic.LoadedScene != GameScenes.MAINMENU || !SettingsSystem.CurrentSettings.DisclaimerAccepted) return;
            _offered = true;
            _notice.TellTheRest();
            if (GameLog.Session == null || !GameLog.Session.LastEndedBadly) return;
            Step = ReportStep.AfterCrash;
            ReportWindow.Singleton.Display = true;
        }

        /// <summary>
        /// The report of a crash, as soon as the others can add their logs
        /// </summary>
        public void WhenBack(string text)
        {
            ReportWindow.Typed = text;
            _whenBack = true;
            Step = ReportStep.Asking;
        }

        private void MakeWhenBack()
        {
            if (!_whenBack) return;
            if (MainSystem.NetworkState < ClientState.Running || HighLogic.LoadedScene < GameScenes.SPACECENTER) _backSince = -1;
            else if (_backSince < 0) _backSince = Time.realtimeSinceStartup;
            else if (Time.realtimeSinceStartup - _backSince > 5 && Step != ReportStep.Collecting)
            {
                _whenBack = false;
                _state = ReportState.Describe();
                _picture = null;
                Make(ReportWindow.Typed, false);
                ReportWindow.Singleton.Display = true;
            }
        }

        #endregion

        #region The report of this player

        /// <param name="withoutWindow">The player hears of the end by a message on the screen</param>
        public void Make(string text, bool withoutWindow = false)
        {
            if (Step == ReportStep.Collecting) return;
            Step = ReportStep.Collecting;
            Notice = "";
            _withoutWindow = withoutWindow;
            text = ReportFile.OneLine(text);
            // Not what: this log is in the reports of others, too.
            LunaLog.Log("[LMP]: The player reports a problem");
            var part = new GameReportPart { State = _state ?? ReportState.Describe(), Picture = _picture, SecondsWithoutFrame = SecondsWithoutFrame };
            LongRunTaskFactory.StartNew(() =>
            {
                try
                {
                    Collect(text, part);
                }
                catch (Exception e)
                {
                    LunaLog.LogError($"[LMP]: The report failed: {e}");
                    Finish(ReportStep.Failed, string.Format(Text.Failed, e.Message));
                }
                finally
                {
                    lock (_lock) _inbox = null;
                }
            });
        }

        private static string Me => SettingsSystem.CurrentSettings.PlayerName;

        private void Collect(string text, GameReportPart part)
        {
            lock (_lock)
            {
                _inbox = null;
                _refusedFor = null;
                _reportId = 0;
                _isTooLate = false;
                _staysOnServer = false;
                _serverIsAhead = null;
                FileOnServer = null;
            }

            var isOnServer = IsOnServer;
            if (isOnServer)
            {
                MessageSender.SendBegin(text);
                var end = Now + SecondsForServer;
                while (_reportId == 0 && _refusedFor == null && Now < end && IsOnServer) Thread.Sleep(20);
                if (_refusedFor.HasValue)
                {
                    var why = _refusedFor == 0 ? Text.OneIsBeingMade : string.Format(Text.Refused, _refusedFor);
                    Finish(ReportStep.Asking, SettingsSystem.CurrentSettings.ShareReports ? $"{why} {Text.YourLogsAreInIt}" : why);
                    return;
                }
            }

            ReportInbox inbox;
            lock (_lock)
            {
                // Without an answer the report has only the own part, and says so.
                _isTooLate = _reportId == 0;
                inbox = _inbox = _inbox ?? new ReportInbox(isOnServer ? new[] { Me, ReportInbox.Server } : new[] { Me }, Now);
                if (_reportId == 0 && isOnServer) inbox.End(ReportInbox.Server, ReportPartState.Silent);
            }

            part.ServerIsAhead = _serverIsAhead;
            var own = MakePart(part);
            if (_staysOnServer) SendPart(_reportId, own, () => true);
            lock (_lock)
            {
                var number = 0;
                if (own == null) inbox.End(Me, ReportPartState.Failed);
                else foreach (var piece in ReportInbox.Split(own)) inbox.Take(Me, number++, ReportInbox.PiecesOf(own), piece, Now);
            }

            var patience = Now + ReportRules.MostSeconds;
            while (true)
            {
                if (!IsOnServer) lock (_lock) foreach (var owner in inbox.Owners.ToArray()) inbox.End(owner, ReportPartState.Gone);
                lock (_lock) if (inbox.IsOver(Now) && (!_staysOnServer || FileOnServer != null || !IsOnServer || Now > patience)) break;
                Thread.Sleep(100);
            }

            Write(text, inbox);
        }

        private void Write(string text, ReportInbox inbox)
        {
            // From here on it is only for this thread, and the window does not have to wait for the disk.
            lock (_lock) _inbox = null;
            Directory.CreateDirectory(Folder);
            var path = Path.GetFullPath(CommonUtil.CombinePaths(Folder, ReportFile.Name(DateTime.Now)));
            using (var zip = GameReportPart.NewZip())
            {
                foreach (var file in ReportFile.Bind(inbox, Me, text)) zip.AddEntry(file.Key, file.Value);
                zip.Save(path);
            }

            Missing = inbox.Owners.Where(o => inbox.StateOf(o) != ReportPartState.Complete)
                .Select(o => string.Format(WhyMissing(inbox.StateOf(o)), o == ReportInbox.Server ? Text.Server : o)).ToArray();
            File = path;
            LunaLog.Log($"[LMP]: The report is ready: {path}, {new FileInfo(path).Length >> 10} KB. Missing: {string.Join(" ", Missing)}");
            Finish(ReportStep.Ready, "");
            if (_withoutWindow) LunaScreenMsg.PostScreenMessage(string.Format(Text.ReadyIn, path), 20, ScreenMessageStyle.UPPER_CENTER);
        }

        private static string WhyMissing(ReportPartState state)
        {
            switch (state)
            {
                case ReportPartState.Declined: return Text.Declined;
                case ReportPartState.Failed: return Text.PartFailed;
                case ReportPartState.Gone: return Text.Gone;
                default: return Text.Silent;
            }
        }

        private void Finish(ReportStep step, string notice)
        {
            Notice = notice;
            Step = step;
            _finished = true;
            if (_withoutWindow && notice != "") LunaScreenMsg.PostScreenMessage(notice, 10, ScreenMessageStyle.UPPER_CENTER);
        }

        public static void OpenFolder(string file)
        {
            if (Application.platform == RuntimePlatform.WindowsPlayer) Process.Start("explorer.exe", $"/select,\"{file.Replace('/', '\\')}\"");
            else Application.OpenURL("file://" + Path.GetDirectoryName(file));
        }

        #endregion

        #region Messages

        internal void Refused(int seconds) => _refusedFor = seconds;

        internal void PartReceived(ReportPartMsgData part)
        {
            lock (_lock)
            {
                if (_inbox == null || part.ReportId != _reportId) return;
                if (part.State == ReportPartState.Coming) _inbox.Take(part.Owner, part.Number, part.Count, part.Piece, Now);
                else _inbox.End(part.Owner, part.State);
            }
        }

        internal void StoredOnServer(ReportStoredMsgData stored)
        {
            if (stored.ReportId == _reportId) FileOnServer = stored.File;
        }

        internal void Asked(ReportRequestMsgData request)
        {
            var isMine = Step == ReportStep.Collecting && request.AskedBy == Me;
            // Half of the ping has passed since the server looked at its clock.
            var serverIsAhead = (new DateTime(request.ServerTime, DateTimeKind.Utc) - DateTime.UtcNow).TotalSeconds + NetworkStatistics.PingSec / 2;
            if (isMine)
            {
                lock (_lock)
                {
                    if (_isTooLate) return;
                    _serverIsAhead = serverIsAhead;
                    _staysOnServer = request.StaysOnServer;
                    _inbox = new ReportInbox(request.StaysOnServer ? new[] { Me } : request.Players.Concat(new[] { ReportInbox.Server, Me }), Now);
                    _reportId = request.ReportId;
                }

                return;
            }

            var id = request.ReportId;
            var asker = request.AskedBy == "" ? Text.Host : request.AskedBy;
            if (!SettingsSystem.CurrentSettings.ShareReports)
            {
                LunaLog.Log($"[LMP]: {asker} reports a problem. This game adds nothing, as the player chose");
                MessageSender.SendEnd(id, ReportPartState.Declined);
                _notice.Tell(string.Format(Text.YouShareNothing, asker));
                return;
            }

            // The server lets nobody ask that often, so whoever does is not our server.
            if (Interlocked.CompareExchange(ref _sending, 1, 0) != 0)
            {
                MessageSender.SendEnd(id, ReportPartState.Failed);
                return;
            }

            LunaLog.Log($"[LMP]: {asker} reports a problem. This game adds its part");
            _notice.Tell(string.Format(Text.YouShare, asker), string.Format(Text.YouShared, asker));
            LongRunTaskFactory.StartNew(() => AddPart(id, serverIsAhead));
        }

        private void AddPart(int id, double serverIsAhead)
        {
            try
            {
                var moment = new Moment();
                Interlocked.Exchange(ref _wanted, moment);
                var hasPicture = moment.Described.WaitOne(TimeSpan.FromSeconds(SecondsForMainLoop)) && moment.PictureTaken.WaitOne(TimeSpan.FromSeconds(SecondsForPicture));
                var part = MakePart(new GameReportPart
                {
                    State = moment.State, Picture = hasPicture ? moment.Picture : null, SecondsWithoutFrame = SecondsWithoutFrame, ServerIsAhead = serverIsAhead
                });
                SendPart(id, part, () => SettingsSystem.CurrentSettings.ShareReports);
            }
            finally
            {
                Interlocked.Exchange(ref _sending, 0);
            }
        }

        /// <summary>
        /// Null when it fails. The parts of the others are still worth something.
        /// </summary>
        private static byte[] MakePart(GameReportPart part)
        {
            try
            {
                return part.Make();
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: The part of this game for the report failed: {e}");
                return null;
            }
        }

        /// <param name="mayGoOn">The player can turn it off meanwhile</param>
        private void SendPart(int id, byte[] part, Func<bool> mayGoOn)
        {
            if (part == null)
            {
                MessageSender.SendEnd(id, ReportPartState.Failed);
                return;
            }

            LunaLog.Log($"[LMP]: Sending {part.Length >> 10} KB for the report");
            var number = 0;
            foreach (var piece in ReportInbox.Split(part))
            {
                if (!IsOnServer) return;
                if (!mayGoOn())
                {
                    LunaLog.Log("[LMP]: The player turned it off, so the rest is not sent");
                    MessageSender.SendEnd(id, ReportPartState.Declined);
                    return;
                }

                MessageSender.SendPiece(id, number++, ReportInbox.PiecesOf(part), piece);
                Thread.Sleep(ReportRules.PieceMs);
            }
        }

        #endregion
    }
}
