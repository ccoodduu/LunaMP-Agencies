using Server.Agency;
using Server.Context;
using Server.Events;
using Server.Log;
using Server.RestorePoints;
using Server.Settings.Structures;
using Server.System.Scenario;
using Server.System.Vessel;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Server.System
{
    public class BackupSystem
    {
        //Subscribe to the exit event so a backup is performed when closing the server
        static BackupSystem() => ExitEvent.ServerClosing += RunBackup;

        private static readonly object LockObj = new object();
        private static readonly TimeSpan PatienceForChanges = TimeSpan.FromSeconds(1);

        public static async Task PerformBackupsAsync(CancellationToken token)
        {
            while (ServerContext.ServerRunning)
            {
                if (ServerContext.PlayerCount > 0)
                {
                    RunBackup();
                }

                try
                {
                    await Task.Delay(IntervalSettings.SettingsStore.BackupIntervalMs, token);
                }
                catch (TaskCanceledException)
                {
                    break;
                }
            }
        }

        public static void RunBackup() => RunBackup(null);

        /// <summary>
        /// Writes everything to its files. Then somebody may copy these, before the vessels and what belongs to them can change again.
        /// </summary>
        internal static void RunBackup(global::System.Action copyFiles)
        {
            // What came last is stored by other threads, and nobody asks for another backup when the last player leaves.
            if (!VesselDataUpdater.WaitForChanges(PatienceForChanges) | !ScenarioDataUpdater.WaitForChanges(PatienceForChanges) | !AgencyScenarioUpdater.WaitForChanges(PatienceForChanges))
                LunaLog.Warning("The last changes take too long, so this backup may not have them");

            lock (LockObj)
            {
                LunaLog.Debug("Performing backups...");
                WarpSystem.BackupSubspaces();
                TimeSystem.BackupStartTime();
                LastPlayed.Backup();
                ScenarioStoreSystem.BackupScenarios();
                AvatarMemorySystem.Backup();
                AgencyStore.PersistAll();
                AgencyScenarioStore.BackupAll();
                MissionLogSystem.Save();
                GoalSystem.Save();
                FirstMissionSystem.Save();
                MarkerSystem.Save();
                lock (AgencyVesselMap.TransactionGate)
                {
                    VesselStoreSystem.BackupVessels();
                    copyFiles?.Invoke();
                }
                LunaLog.Debug("Backups done");
            }
        }
    }
}
