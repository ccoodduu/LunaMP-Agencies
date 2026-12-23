using LmpClient.Base;
using LmpClient.Network;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Enums;
using LmpCommon.Hosting;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace LmpClient.Systems.Hosting
{
    public enum HostState
    {
        NoServer,
        Starting,
        Running,
        Stopping
    }

    /// <summary>
    /// Starts, joins and stops the server on this computer, see docs/design/host-from-game.md
    /// </summary>
    public class HostSystem : System<HostSystem>
    {
        /// <summary>In the KSP folder, where the zip is unpacked.</summary>
        public const string FolderName = "LunaMultiplayerServer";
        private const int LinesOfLog = 4;

        private ServerProcess _process;
        private DateTime _startedAt;
        private string _start;
        private bool _joinWhenReady;

        public HostSystem() => SetupRoutine(new RoutineDefinition(500, RoutineExecution.Update, Look));

        public override string SystemName { get; } = nameof(HostSystem);
        protected override bool AlwaysEnabled => true;

        /// <summary>The server of the zip is for Windows.</summary>
        public static bool Available => Application.platform == RuntimePlatform.WindowsPlayer;

        public HostState State { get; private set; }

        /// <summary>The one beside GameData, or else the one that the player chose.</summary>
        public ServerFolder Folder { get; private set; }
        public bool HasProgram { get; private set; }

        /// <summary>Nobody has played there yet, so the host can choose a preset and a password.</summary>
        public bool IsNew { get; private set; }

        /// <summary>The server in the folder, or null.</summary>
        public RunningServer Server { get; private set; }

        /// <summary>The end of the log after the server ended by itself, or what kept it from starting.</summary>
        public List<string> Failure { get; private set; } = new List<string>();

        /// <summary>Only the KSP folder that started a server may stop it.</summary>
        public bool CanStop => (State == HostState.Starting || State == HostState.Running) && (_process != null || Server != null && Server.Start.Length > 0
            && string.Equals(Server.Game, Game, StringComparison.OrdinalIgnoreCase));

        private static string Game => Path.GetFullPath(MainSystem.KspPath).TrimEnd('\\', '/');

        private static ServerFolder FindFolder()
        {
            var beside = new ServerFolder(Path.Combine(Game, FolderName));
            var chosen = SettingsSystem.CurrentSettings.ServerFolder.Trim().Trim('"');
            return beside.HasProgram || chosen.Length == 0 || chosen.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ? beside : new ServerFolder(chosen);
        }

        /// <param name="preset">For a new universe, see Documentation/Presets.md</param>
        /// <param name="password">For a new universe</param>
        public void Start(string preset, string password)
        {
            if (State != HostState.NoServer || !HasProgram) return;

            Failure = new List<string>();
            _start = Guid.NewGuid().ToString("N");
            _startedAt = DateTime.UtcNow;
            var written = new List<string>();
            try
            {
                var isNew = Folder.IsNew;
                if (isNew) written = Folder.Prepare(ServerName(), password, (TerrainQuality)PQSCache.PresetList.presetIndex);
                _process = ServerProcess.Start(Folder, Game, _start, isNew ? "--preset " + preset : "");
                _joinWhenReady = true;
                State = HostState.Starting;
                LunaLog.Log($"[LMP]: Starting the server in {Folder.Location}");
            }
            catch (Exception e) // no permission, a full disk, a virus scanner
            {
                LunaLog.LogError($"[LMP]: The server does not start: {e}");
                Failure = new List<string> { e.Message };
                ServerFolder.TakeBack(written);
            }
        }

        private static string ServerName()
        {
            var name = SettingsSystem.CurrentSettings.PlayerName + "'s server";
            return name.Length <= 30 ? name : name.Substring(0, 30);
        }

        public void Join()
        {
            if (State == HostState.Running && MainSystem.NetworkState == ClientState.Disconnected && HighLogic.LoadedScene == GameScenes.MAINMENU)
                NetworkConnection.ConnectToServer("127.0.0.1", Server.Port, Folder.Password);
        }

        /// <summary>
        /// Asks the server to save and to end. It tells the players. Also called when the game ends.
        /// </summary>
        public void Stop()
        {
            if (!CanStop) return;
            try
            {
                Folder.AskToStop(_process != null ? _start : Server.Start);
                State = HostState.Stopping;
                _joinWhenReady = false;
                LunaLog.Log("[LMP]: Asking the server to stop");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                LunaLog.LogError($"[LMP]: The server cannot be asked to stop: {e}");
            }
        }

        private void Look()
        {
            if (!Available || HighLogic.LoadedScene < GameScenes.MAINMENU || State == HostState.NoServer && HighLogic.LoadedScene != GameScenes.MAINMENU) return;
            try
            {
                if (State == HostState.NoServer) Folder = FindFolder();
                HasProgram = Folder.HasProgram;
                IsNew = Folder.IsNew;
                Server = Folder.Find();
                Follow();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // Without this a folder that we may not read would end the multiplayer game.
                LunaLog.LogError($"[LMP]: Cannot look at the server's folder: {e.Message}");
            }
        }

        private void Follow()
        {
            if (Server == null)
            {
                // It has not said anything yet, or a supervisor is about to start the next one.
                if (State == HostState.NoServer || _process != null && !_process.HasEnded) return;

                if (State != HostState.Stopping && _process != null) Failure = Folder.LastLogLines(LinesOfLog, _startedAt);
                State = HostState.NoServer;
                _process = null;
                return;
            }

            Failure = new List<string>();
            if (State == HostState.Stopping) return;

            State = Server.Ready ? HostState.Running : HostState.Starting;
            if (State != HostState.Running || !_joinWhenReady) return;

            _joinWhenReady = false;
            Join();
        }
    }
}
