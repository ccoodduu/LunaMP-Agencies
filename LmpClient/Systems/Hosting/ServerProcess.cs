using LmpClient.Localization;
using LmpCommon.Hosting;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

namespace LmpClient.Systems.Hosting
{
    /// <summary>
    /// The server, which runs in a minimized window of its own.
    /// </summary>
    internal sealed class ServerProcess
    {
        private const uint Synchronize = 0x100000, QueryLimitedInformation = 0x1000;
        private const uint StillRuns = 0x102;
        private const int MillisecondsToStart = 20000;

        private readonly IntPtr _handle;

        private ServerProcess(IntPtr handle) => _handle = handle;

        /// <summary>
        /// The console of Windows starts it and ends at once. If the server was started by the game itself, Steam could take KSP for still
        /// running after a crash, and end the server unsaved together with it.
        /// </summary>
        /// <returns>Null when it started, but ended or cannot be found already.</returns>
        /// <exception cref="Win32Exception">Windows did not start it.</exception>
        public static ServerProcess Start(ServerFolder folder, string game, string start, string arguments)
        {
            // The folder is not part of the command, where some letters would have a meaning.
            var console = new ProcessStartInfo("cmd.exe", $"/d /c start \"LMP server\" /min .\\{ServerFolder.Program} {arguments}")
            {
                WorkingDirectory = folder.Location, UseShellExecute = false, CreateNoWindow = true
            };
            // The server inherits them, and a supervisor passes them on.
            console.EnvironmentVariables[ServerFolder.GameVariable] = game;
            console.EnvironmentVariables[ServerFolder.StartVariable] = start;
            using (var process = Process.Start(console))
            {
                if (process == null || !process.WaitForExit(MillisecondsToStart) || process.ExitCode != 0)
                    throw new Win32Exception(string.Format(LocalizationContainer.HostText.NotStartedByWindows, folder.ProgramPath));
            }

            return Find(folder);
        }

        /// <summary>
        /// Or null. With a supervisor there are two, and the first one is the last to end.
        /// </summary>
        public static ServerProcess Find(ServerFolder folder)
        {
            var servers = Process.GetProcessesByName(System.IO.Path.GetFileNameWithoutExtension(ServerFolder.Program));
            try
            {
                var handles = servers.Where(s => IsIn(folder, s)).OrderBy(s => s.StartTime)
                    .Select(s => OpenProcess(Synchronize | QueryLimitedInformation, false, s.Id)).Where(h => h != IntPtr.Zero);
                return handles.Select(h => new ServerProcess(h)).FirstOrDefault();
            }
            finally
            {
                foreach (var server in servers) server.Dispose();
            }
        }

        private static bool IsIn(ServerFolder folder, Process process)
        {
            try
            {
                return string.Equals(process.MainModule.FileName, folder.ProgramPath, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception)
            {
                return false; // ended, or of another user
            }
        }

        public bool HasEnded => WaitForSingleObject(_handle, 0) != StillRuns;

        /// <summary>After it has ended.</summary>
        public int ExitCode => GetExitCodeProcess(_handle, out var code) ? code : -1;

        [DllImport("kernel32")]
        private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);

        [DllImport("kernel32")]
        private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

        [DllImport("kernel32")]
        private static extern bool GetExitCodeProcess(IntPtr handle, out int code);
    }
}
