using Server.Diagnostics;
using Lidgren.Network;
using LmpCommon.Connection;
using LmpCommon;
using LmpCommon.Time;
using Server.Agency;
using Server.Client;
using Server.Command;
using Server.Context;
using Server.Discord;
using Server.Events;
using Server.Exit;
using Server.Hosting;
using Server.Log;
using Server.Plugin;
using Server.RestorePoints;
using Server.Server;
using Server.Settings;
using Server.Settings.Structures;
using Server.System;
using Server.Upnp;
using Server.Utilities;
using Server.Web;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.CommandLine;

namespace Server
{
    public class MainServer
    {
        public static readonly TaskFactory LongRunTaskFactory = new TaskFactory(TaskCreationOptions.LongRunning, TaskContinuationOptions.None);

        private static readonly TaskCompletionSource<bool> QuitSignal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        private static readonly WinExitSignal ExitSignal = OperatingSystem.IsWindows() ? new WinExitSignal() : null;

        private static readonly List<Task> TaskContainer = new List<Task>();

        public static readonly CancellationTokenSource CancellationTokenSrc = new CancellationTokenSource();

        private static PosixSignalRegistration[] Signals;
        private static int Ending;
        internal static bool IsEnding => Volatile.Read(ref Ending) == 1;
        private static bool MemoryDiagnosticsEnabled;
        private static bool VerboseDiagnosticsEnabled;
        private static string Preset;
        private static string PointToGoBackTo;

        public static Task Main(string[] args)
        {
            // Memory diagnostics are an opt-in operator tool. Gating them on a CLI flag
            // (rather than just the IntervalSettings entry) keeps the production log clean
            // by default and means turning diagnostics on for a hosted server is a single
            // launcher edit, not an XML edit followed by a restart.
            Option<bool> memoryDiagnosticsOption = new("--memorydiag")
            {
                Description = "Log periodic server memory diagnostics"
            };

            //Verify the .NET runtime before anything else so we can give users a clear,
            //actionable message instead of failing later with a confusing error.
            DotNetRuntimeChecker.EnsureCorrectRuntimeOrExit();

            Option<DirectoryInfo> dataDirectoryOption = new("--data-directory", ["-d"])
            {
                Description = "The location to store the server runtime data",
                DefaultValueFactory = parseResult => new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory)
            };

            dataDirectoryOption.AcceptExistingOnly();

            Option<bool> verboseDiagnosticsOption = new("--verbose-diagnostics")
            {
                Description = "Enable bounded multiplayer playtest diagnostics for this run"
            };

            Option<bool> downgradeEconomyOption = new("--downgrade-agency-economy")
            {
                Description = "Convert Universe/AgencyEconomy.json from agencies.9 back to the agencies.8 format and exit. Run with the server stopped"
            };

            Option<string> presetOption = new("--preset")
            {
                Description = "Write a set of agency settings to Config/GeneralSettings.xml before starting"
            };
            presetOption.AcceptOnlyFromAmong(ServerPresets.Names.ToArray());

            Option<bool> listPointsOption = new("--list-points")
            {
                Description = "List the restore points and exit"
            };

            Option<string> goBackOption = new("--goback")
            {
                Description = "Go back to a restore point, by its number or name in --list-points, and start. Stop the server first; while it runs, type /goback there"
            };

            Option<int> supervisorOption = new(Supervisor.Option) { Hidden = true };
            Option<bool> restartedOption = new(Supervisor.RestartOption) { Hidden = true };

            RootCommand rootCommand = new("Luna Multiplayer Server");
            rootCommand.Options.Add(dataDirectoryOption);
            rootCommand.Options.Add(memoryDiagnosticsOption);
            rootCommand.Options.Add(verboseDiagnosticsOption);
            rootCommand.Options.Add(downgradeEconomyOption);
            rootCommand.Options.Add(presetOption);
            rootCommand.Options.Add(listPointsOption);
            rootCommand.Options.Add(goBackOption);
            rootCommand.Options.Add(supervisorOption);
            rootCommand.Options.Add(restartedOption);

            rootCommand.SetAction((parseResult, cancellationToken) =>
            {
                ServerContext.SetDataDirectory(parseResult.GetValue(dataDirectoryOption).FullName);
                MemoryDiagnosticsEnabled = parseResult.GetValue(memoryDiagnosticsOption);
                VerboseDiagnosticsEnabled = parseResult.GetValue(verboseDiagnosticsOption);
                if (parseResult.GetValue(downgradeEconomyOption))
                {
                    // Runs before any server state exists: no settings, agency store or network. Main returns a Task, so the exit code goes through Environment.
                    Environment.ExitCode = AgencyEconomyDowngrade.Run(ServerContext.UniverseDirectory);
                    return Task.CompletedTask;
                }
                if (parseResult.GetValue(listPointsOption))
                {
                    RestorePointSystem.PrintList();
                    return Task.CompletedTask;
                }
                Preset = parseResult.GetValue(presetOption);
                PointToGoBackTo = parseResult.GetValue(goBackOption);
                LastingArguments = new[] { dataDirectoryOption.Name, Path.TrimEndingDirectorySeparator(ServerContext.DataDirectory) }
                    .Concat(MemoryDiagnosticsEnabled ? new[] { memoryDiagnosticsOption.Name } : Array.Empty<string>())
                    .Concat(VerboseDiagnosticsEnabled ? new[] { verboseDiagnosticsOption.Name } : Array.Empty<string>()).ToArray();
                Supervisor.ProcessId = parseResult.GetValue(supervisorOption);
                IsRestarted = parseResult.GetValue(restartedOption);
                if (!Supervisor.IsPresent && !Debugger.IsAttached)
                {
                    Environment.ExitCode = Supervisor.Run(args, LastingArguments);
                    return Task.CompletedTask;
                }
                return RunServerAsync(cancellationToken);
            });

            return rootCommand.Parse(args).InvokeAsync(new InvocationConfiguration {ProcessTerminationTimeout = null}, CancellationTokenSrc.Token);
        }

        /// <summary>
        /// A preset or a restore point on the command line is for one start. After a restart it would undo what the host did meanwhile.
        /// </summary>
        private static string[] LastingArguments = Array.Empty<string>();
        private static bool IsRestarted;

        private static async Task RunServerAsync(CancellationToken cancellationToken)
        {
            try
            {
                // Force culture to en-US to avoid 'System.Net.Sockets.resources' assembly load error.
                var ci = new CultureInfo("en-US");
                Thread.CurrentThread.CurrentCulture = ci;
                Thread.CurrentThread.CurrentUICulture = ci;

                if (OperatingSystem.IsWindows())
                    Console.Title = $"LMP {LmpVersioning.CurrentVersion}";

                Console.OutputEncoding = Encoding.UTF8;

                LunaLog.Info("Remember! Quit the server by using 'Control + C' so a backup is properly made before closing!");
                LunaLog.Info("Documentation available at https://github.com/LunaMultiplayer/LunaMultiplayer/wiki");

                if (OperatingSystem.IsWindows())
                    ExitSignal.Exit += (sender, args) => _ = ExitAsync();
                else
                {
                    //Register the ctrl+c event and exit signals if we are on linux
                    Signals = new[] { PosixSignal.SIGINT, PosixSignal.SIGTERM, PosixSignal.SIGHUP }.Select(signal => PosixSignalRegistration.Create(signal, context =>
                    {
                        context.Cancel = true;
                        _ = ExitAsync();
                    })).ToArray();
                }

                //We disable quick edit as otherwise when you select some text for copy/paste then you can't write to the console and server freezes
                //This just happens on windows....
                if (OperatingSystem.IsWindows())
                    ConsoleUtil.DisableConsoleQuickEdit();

                //We cannot run more than 6 instances ofd servers + clients as otherwise the sync time will fail (30 seconds / 5 seconds = 6) but we use 3 for safety
                if (GetRunningInstances() > 3)
                    throw new HandledException("Cannot run more than 3 servers at a time!");

                //Start the server clock
                ServerContext.ServerClock.Start();

                ServerContext.ServerStarting = true;

                //Set day for log change
                ServerContext.Day = LunaNetworkTime.Now.Day;

                LunaLog.Normal($"Luna Server version: {LmpVersioning.CurrentVersion} ({AppContext.BaseDirectory})");
                LunaLog.Normal($"Server Data Directory: {ServerContext.DataDirectory}");
                OwnFolder.Take();

                // Truncate the craft create/remove audit file so each server run starts with a clean log.
                CraftCreationAndRemovalLog.Initialize();

                RestorePointSystem.GoBackIfOrdered(PointToGoBackTo);
                Universe.CheckUniverse();
                LoadSettingsAndGroups();
                RestorePointSystem.SaveAtStart();

                // Opt-in self-update, before anything is loaded or listened on. When the helper has been started this process
                // must leave at once: the helper waits for it to exit, swaps the files and relaunches the server.
                // Only when the host starts it: after a restart or going back the players join again with the build that they have.
                if (!IsRestarted && !RestorePointSystem.IsAtPoint && await AgenciesServerUpdater.TryUpdateAtBootAsync(AgenciesServerUpdater.HttpFetch, AppContext.BaseDirectory, LastingArguments, Environment.CurrentDirectory, psi =>
                    {
                        RestorePointSystem.SaveBeforeUpdate();
                        Process.Start(psi);
                    }, pidOverride: Supervisor.IsPresent ? Supervisor.ProcessId : null))
                    Environment.Exit(0);

                PlaytestDiagnostics.Configure(VerboseDiagnosticsEnabled);
                VesselStoreSystem.LoadExistingVessels();
                var scenariosCreated = ScenarioSystem.GenerateDefaultScenarios();
                ScenarioStoreSystem.LoadExistingScenarios(scenariosCreated);
                AvatarMemorySystem.Load();
                AgencyStore.LoadExistingAgencies();
                AgencyScenarioStore.LoadAllExisting();
                AgencyVesselMap.Load();
                AgencyCommNetStore.Load();
                AgencyVisibilityStore.Load();
                if (GeneralSettings.SettingsStore.AgencyVesselOwnership) { AgencyVesselMap.RecoverJournal(); if (!AgencyVesselMap.Ready) throw new global::System.IO.InvalidDataException("Ownership data unavailable."); }
                AgencyEconomyStore.Load();
                if (AgencyEconomyStore.Enabled && !AgencyEconomyStore.Ready) throw new global::System.IO.InvalidDataException("Economy recovery required.");
                AgencyVesselMap.ClearPendingSplits();
                AgencyLaunchSiteStore.Load();
                MissionLogSystem.Load();
                GoalSystem.Load();
                FirstMissionSystem.Load();
                AgencyMigration.RunIfNeeded();
                AgencySystem.EnsureCommonAgency();

                // Defensive: reconcile each agency's headline entity values
                // (funds/sci/rep/techCount) with what the per-agency scenario
                // ConfigNodes actually contain. This corrects any drift from
                // earlier migrations or third-party edits to Universe files.
                // When kerbals are per-agency, the first boot copies the global
                // roster into folderless legacy agencies once (marker file);
                // later folderless agencies are initialised as new.
                if (GeneralSettings.SettingsStore.AgencyKerbalsPerAgency)
                {
                    AgencyKerbalStore.MigrateGlobalKerbalsIfNeeded();
                }
                else AgencyKerbalStore.ReturnToGlobalRosterIfNeeded();
                KerbalSystem.BringLostCrewHome();

                if (GeneralSettings.SettingsStore.AgencyScansatPerAgency)
                {
                    AgencyScansatMigration.RunIfNeeded();
                }

                // Rebuild the cross-agency "first to X" claim registry from
                // each agency's persisted FirstAchievements dict. Always-on,
                // since the leaderboard surface is always-on.
                AgencyAchievementRegistry.RebuildFromAgencies();

                foreach (var a in AgencyStore.Agencies.Values)
                {
                    AgencyMigration.SyncEntityFromScenarios(a);
                    AgencyStore.PersistAgency(a);
                }

                LunaLog.Info($"[Agency] Loaded {AgencyStore.Agencies.Count} agencies at startup.");
                AgencyLaunchSiteStore.WarnUnassignedAgencies();
                PlaytestDiagnostics.Snapshot("startup.agencies-loaded");
                LmpPluginHandler.LoadPlugins();
                WarpSystem.Reset();
                TimeSystem.Reset();
                LastPlayed.Load();
                RestorePointSystem.ContinueAtPoint();

                LunaLog.Normal($"Starting '{GeneralSettings.SettingsStore.ServerName}' on Address {ConnectionSettings.SettingsStore.ListenAddress} Port {ConnectionSettings.SettingsStore.Port}... ");

                LidgrenServer.SetupLidgrenServer();
                await LmpPortMapper.OpenLmpPortAsync();
                ServerContext.ServerRunning = true;
                WebServer.StartWebServer();

                //Do not add the command handler thread to the TaskContainer as it's a blocking task
                _ = LongRunTaskFactory.StartNew(CommandHandler.ThreadMainAsync, cancellationToken);

                TaskContainer.Add(LongRunTaskFactory.StartNew(LmpPortMapper.RefreshUpnpPortAsync, cancellationToken));
                TaskContainer.Add(LongRunTaskFactory.StartNew(LogThread.RunLogThreadAsync, cancellationToken));
                TaskContainer.Add(LongRunTaskFactory.StartNew(ClientMainThread.ThreadMainAsync, cancellationToken));

                TaskContainer.Add(LongRunTaskFactory.StartNew(() => SharedClockSystem.RunAsync(cancellationToken), cancellationToken));
                TaskContainer.Add(LongRunTaskFactory.StartNew(() => QuicksaveSystem.RunAsync(cancellationToken), cancellationToken));
                TaskContainer.Add(LongRunTaskFactory.StartNew(() => BackupSystem.PerformBackupsAsync(cancellationToken), cancellationToken));
                TaskContainer.Add(DiscordSystem.RunAsync(cancellationToken));
                TaskContainer.Add(LongRunTaskFactory.StartNew(() => RestorePointSystem.RunAsync(cancellationToken), cancellationToken));
                TaskContainer.Add(LongRunTaskFactory.StartNew(LidgrenServer.StartReceivingMessagesAsync, cancellationToken));
                TaskContainer.Add(LongRunTaskFactory.StartNew(LidgrenMasterServer.RegisterWithMasterServerAsync, cancellationToken));
                TaskContainer.Add(LongRunTaskFactory.StartNew(LidgrenMasterServer.CheckNATTypeAsync, cancellationToken));

                TaskContainer.Add(LongRunTaskFactory.StartNew(VersionChecker.RefreshLatestVersionAsync, cancellationToken));
                TaskContainer.Add(LongRunTaskFactory.StartNew(VersionChecker.DisplayNewVersionMsgAsync, cancellationToken));

                if (MemoryDiagnosticsEnabled)
                {
                    LunaLog.Normal("Memory diagnostics enabled (--memorydiag). [MemDiag] lines will be written to the log.");
                    TaskContainer.Add(LongRunTaskFactory.StartNew(() => MemoryDiagnosticsLogger.LogMemoryDiagnosticsAsync(CancellationTokenSrc.Token), CancellationTokenSrc.Token).Unwrap());
                }
                TaskContainer.Add(LongRunTaskFactory.StartNew(() => GcSystem.PerformGarbageCollectionAsync(cancellationToken), cancellationToken));
                while (ServerContext.ServerStarting)
                    await Task.Delay(500, cancellationToken);

                LunaLog.Normal("All systems up and running. Поехали!");
                OwnFolder.Ready(ConnectionSettings.SettingsStore.Port, ExitAsync);
                LmpPluginHandler.FireOnServerStart();

                await QuitSignal.Task;

                LmpPluginHandler.FireOnServerStop();

                LunaLog.Normal("So long and thanks for all the fish!");
            }
            catch (Exception e)
            {
                LunaLog.Fatal(e is HandledException ? e.Message : $"Error in main server thread, Exception: {e}");
                if (RestorePointSystem.All().Count > 0)
                    LunaLog.Normal("If the server does not start any more, go back to a restore point: see \"Going back\" in INSTALL.md, or start it with --list-points");
                if (Environment.ExitCode == Supervisor.RestartExitCode) return;
                Environment.ExitCode = 1;
                if (OperatingSystem.IsWindows() && !OwnFolder.StartedByGame) Console.ReadLine(); //Avoid closing automatically
            }
        }

        private static void LoadSettingsAndGroups()
        {
            LunaLog.Debug("Loading groups...");
            GroupSystem.LoadGroups();
            MarkerSystem.Load();
            if (Preset != null) ServerPresets.Apply(Preset);
            LunaLog.Debug("Loading settings...");
            SettingsHandler.LoadSettings();
            SettingsHandler.ValidateDifficultySettings();
            DefaultSettingsChecker.WarnIfUsingDefaults();

            if (GeneralSettings.SettingsStore.ModControl)
            {
                LunaLog.Debug("Loading mod control...");
                ModFileSystem.LoadModFile();
            }

            if (OperatingSystem.IsWindows())
            {
                Console.Title += $" ({GeneralSettings.SettingsStore.ServerName})";
#if DEBUG
                Console.Title += " DEBUG";
#endif
            }
        }

        /// <summary>
        /// Return the number of running instances.
        /// </summary>
        private static int GetRunningInstances() => Process.GetProcessesByName("LunaServer.exe").Length;

        /// <summary>
        /// Saves the universe, tells the players and ends the server
        /// </summary>
        public static Task ExitAsync() => EndAsync(ConnectionProblems.ServerStopped, 0);

        /// <summary>
        /// Ends this process in the same way, but the supervisor starts the next one
        /// </summary>
        public static Task RestartAsync(string reason) => EndAsync(reason, Supervisor.RestartExitCode);

        private static async Task EndAsync(string reason, int exitCode)
        {
            if (Interlocked.Exchange(ref Ending, 1) == 1) return;
            // The universe is not loaded yet, so there is nothing to save and saving would overwrite it.
            if (!ServerContext.ServerRunning) Environment.Exit(0);
            Environment.ExitCode = exitCode;
            try
            {
                LunaLog.Normal($"{reason}. Please wait until everything is saved");
                // Windows ends the process a few seconds after somebody closed the window, so this comes first.
                BackupSystem.RunBackup();
                ServerContext.Shutdown(reason);

                await CancellationTokenSrc.CancelAsync();
                await Task.WhenAll(TaskContainer);
                for (var i = 0; i < 30 && LidgrenServer.Server.Status != NetPeerStatus.NotRunning; i++) await Task.Delay(100);
                ExitEvent.Exit();
            }
            catch (Exception e)
            {
                LunaLog.Error($"The server could not end in an orderly way: {e}");
            }
            finally
            {
                QuitSignal.TrySetResult(true);
            }
        }
    }
}
