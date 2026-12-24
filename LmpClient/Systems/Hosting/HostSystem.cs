using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Network;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Agency;
using LmpCommon.Enums;
using LmpCommon.Hosting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        /// <summary>A server takes the lock of its folder within seconds. An older one never does, and nothing tells us how far it is.</summary>
        private const float SecondsToHearOfServer = 60;
        private const float SecondsToStart = 120, SecondsToStop = 60;
        /// <summary>What Windows gives a program whose window somebody closed.</summary>
        private const int WindowClosed = unchecked((int)0xC000013A);

        private ServerProcess _process;
        private DateTime _startedAt;
        private string _start;
        private List<string> _written = new List<string>();
        private bool _joinWhenReady;
        private HostState _state;
        private float _stateSince;

        public HostSystem() => SetupRoutine(new RoutineDefinition(500, RoutineExecution.Update, Look));

        public override string SystemName { get; } = nameof(HostSystem);
        protected override bool AlwaysEnabled => true;

        /// <summary>The server of the zip is for Windows.</summary>
        public static bool Available => Application.platform == RuntimePlatform.WindowsPlayer;

        public HostState State
        {
            get => _state;
            private set
            {
                if (_state != value) _stateSince = Time.realtimeSinceStartup;
                _state = value;
            }
        }

        /// <summary>The player should look at the server's own window.</summary>
        public bool TakesLong => State == HostState.Starting && HasLasted(SecondsToStart) || State == HostState.Stopping && HasLasted(SecondsToStop);

        /// <summary>The one beside GameData, or else the one that the player chose.</summary>
        public ServerFolder Folder { get; private set; }
        public bool HasProgram { get; private set; }
        public bool IsChosenFolder { get; private set; }

        /// <summary>The build of the server in the folder. It refuses a game of another build.</summary>
        public int ServerBuild { get; private set; }
        public bool IsUpdating { get; private set; }

        /// <summary>Nobody has played there yet, so the host can choose a preset and a password.</summary>
        public bool IsNew { get; private set; }

        /// <summary>The server in the folder, or null.</summary>
        public RunningServer Server { get; private set; }

        /// <summary>Lines about why the server does not run any more or did not start.</summary>
        public List<string> Failure { get; private set; } = new List<string>();

        /// <summary>Only the KSP folder that started a server may stop it.</summary>
        public bool CanStop => (State == HostState.Starting || State == HostState.Running) && (_start != null || Server != null && Server.Start.Length > 0
            && string.Equals(Server.Game, Game, StringComparison.OrdinalIgnoreCase));

        private static string Game => Path.GetFullPath(MainSystem.KspPath).TrimEnd('\\', '/');

        private static HostText Text => LocalizationContainer.HostText;

        private bool HasLasted(float seconds) => Time.realtimeSinceStartup - _stateSince > seconds;

        private void FindFolder()
        {
            Folder = new ServerFolder(Path.Combine(Game, FolderName));
            var chosen = SettingsSystem.CurrentSettings.ServerFolder.Trim().Trim('"');
            IsChosenFolder = !Folder.HasProgram && Path.IsPathRooted(chosen) && chosen.IndexOfAny(Path.GetInvalidPathChars()) < 0;
            if (IsChosenFolder) Folder = new ServerFolder(Path.GetFullPath(chosen).TrimEnd('\\', '/'));
        }

        /// <param name="preset">For a new universe, see Documentation/Presets.md</param>
        /// <param name="password">For a new universe</param>
        public void Start(string preset, string password)
        {
            if (State != HostState.NoServer || !HasProgram || ServerBuild != AgenciesBuild.Number || IsUpdating) return;

            Failure = new List<string>();
            _startedAt = DateTime.UtcNow;
            try
            {
                var isNew = Folder.IsNew;
                if (isNew) _written = Folder.Prepare(ServerName(), password, (TerrainQuality)PQSCache.PresetList.presetIndex);
                var start = Guid.NewGuid().ToString("N");
                _process = ServerProcess.Start(Folder, Game, start, isNew ? "--preset " + preset : "");
                _start = start;
                _joinWhenReady = true;
                State = HostState.Starting;
                LunaLog.Log($"[LMP]: Starting the server in {Folder.Location}");
            }
            catch (Exception e) // no permission, a full disk, a virus scanner
            {
                LunaLog.LogError($"[LMP]: The server does not start: {e}");
                Forget(Text.NotStarted, e.Message);
            }
        }

        /// <summary>
        /// Gets the server that belongs to this game. Never an older one, because it may not understand the universe any more. Without a server it
        /// goes beside GameData, because in the other folder can be anything.
        /// </summary>
        public void UpdateServer()
        {
            if (State != HostState.NoServer || ServerBuild >= AgenciesBuild.Number || IsUpdating) return;

            Failure = new List<string>();
            IsUpdating = true;
            var folder = HasProgram ? Folder : new ServerFolder(Path.Combine(Game, FolderName));
            LunaLog.Log($"[LMP]: Updating the server in {folder.Location} from agencies.{ServerBuild}");
            MainSystem.Singleton.StartCoroutine(HostUpdate.Run(folder, (problem, isDownloaded) =>
            {
                IsUpdating = false;
                if (problem == null) return;
                LunaLog.LogError($"[LMP]: The server is not updated: {problem}");
                var zip = AgenciesBuild.AssetName(AgenciesBuild.HostAssetPrefix, AgenciesBuild.Tag);
                Failure = new List<string> { isDownloaded ? Text.NotUpdated : string.Format(Text.NotDownloaded, zip, folder.Location), problem };
            }));
        }

        private static string ServerName()
        {
            var name = string.Format(Text.ServerName, SettingsSystem.CurrentSettings.PlayerName);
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
                Folder.AskToStop(_start ?? Server.Start);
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
            if (!Available || IsUpdating || HighLogic.LoadedScene < GameScenes.MAINMENU || State == HostState.NoServer && HighLogic.LoadedScene != GameScenes.MAINMENU) return;
            try
            {
                if (State == HostState.NoServer) FindFolder();
                HasProgram = Folder.HasProgram;
                IsNew = Folder.IsNew;
                ServerBuild = HasProgram ? Folder.Build : 0;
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
                if (State != HostState.NoServer) FollowSilentServer();
                return;
            }

            if (State == HostState.NoServer) _process = ServerProcess.Find(Folder);
            Failure = new List<string>();
            _written.Clear();
            if (State == HostState.Stopping) return;

            // The file can still be that of an earlier start.
            State = Server.Ready && (_start == null || Server.Start == _start) ? HostState.Running : HostState.Starting;
            if (State != HostState.Running || !_joinWhenReady) return;

            _joinWhenReady = false;
            Join();
        }

        private void FollowSilentServer()
        {
            var mayRun = _process == null ? State == HostState.Starting : !_process.HasEnded;
            if (!mayRun)
            {
                Forget(State == HostState.Stopping ? new string[0] : WhyItEnded());
            }
            else if (State == HostState.Running)
            {
                State = HostState.Starting; // the supervisor starts the next one, for example to go back to a restore point
            }
            else if (HasLasted(SecondsToHearOfServer))
            {
                Forget(string.Format(Text.Silent, Folder.Location));
            }
        }

        private string[] WhyItEnded()
        {
            var fatal = Folder.FatalLines(LinesOfLog, _startedAt);
            if (fatal.Count > 0) return fatal.Prepend(Text.Ended).ToArray();

            var code = _process?.ExitCode ?? 0;
            return code == 0 && State == HostState.Running || code == WindowClosed ? new string[0]
                : new[] { string.Format(Text.EndedWithCode, Folder.Location, code < 0 ? code.ToString("X8") : code.ToString()) };
        }

        private void Forget(params string[] why)
        {
            // It ended before it did anything, so the host can still choose.
            if (!Folder.HasUniverse) ServerFolder.TakeBack(_written);
            _written.Clear();
            _process = null;
            _start = null;
            _joinWhenReady = false;
            _startedAt = default(DateTime);
            State = HostState.NoServer;
            Failure = why.ToList();
        }
    }
}
