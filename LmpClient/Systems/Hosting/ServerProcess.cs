using LmpCommon.Hosting;
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace LmpClient.Systems.Hosting
{
    /// <summary>
    /// Starts the server in a minimized window of its own. .NET's Process opens the window in front of the game, or lets Windows ask first
    /// whether a downloaded program may run, behind the game.
    /// </summary>
    internal sealed class ServerProcess
    {
        private const uint CreateNewConsole = 0x10;
        private const int UseShowWindow = 1;
        private const short ShowMinimizedWithoutFocus = 7;
        private const uint StillRuns = 0x102;

        private readonly IntPtr _handle;

        private ServerProcess(IntPtr handle) => _handle = handle;

        /// <exception cref="Win32Exception">Windows did not start it.</exception>
        public static ServerProcess Start(ServerFolder folder, string game, string start, string arguments)
        {
            var startup = new StartupInfo { ShowWindow = ShowMinimizedWithoutFocus, Flags = UseShowWindow };
            startup.Size = Marshal.SizeOf(startup);
            // The server inherits them, and a supervisor passes them on.
            Environment.SetEnvironmentVariable(ServerFolder.GameVariable, game);
            Environment.SetEnvironmentVariable(ServerFolder.StartVariable, start);
            try
            {
                if (!CreateProcess(folder.ProgramPath, $"\"{folder.ProgramPath}\" {arguments}", IntPtr.Zero, IntPtr.Zero, false,
                        CreateNewConsole, IntPtr.Zero, folder.Location, ref startup, out var process))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                CloseHandle(process.Thread);
                return new ServerProcess(process.Process);
            }
            finally
            {
                Environment.SetEnvironmentVariable(ServerFolder.GameVariable, null);
                Environment.SetEnvironmentVariable(ServerFolder.StartVariable, null);
            }
        }

        public bool HasEnded => WaitForSingleObject(_handle, 0) != StillRuns;

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateProcess(string program, string commandLine, IntPtr processAttributes, IntPtr threadAttributes, bool inheritHandles,
            uint flags, IntPtr environment, string folder, ref StartupInfo startup, out ProcessInformation process);

        [DllImport("kernel32")]
        private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

        [DllImport("kernel32")]
        private static extern bool CloseHandle(IntPtr handle);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct StartupInfo
        {
            public int Size;
            public string Reserved, Desktop, Title;
            public int X, Y, Width, Height, Columns, Rows, Colors, Flags;
            public short ShowWindow, ReservedSize;
            public IntPtr ReservedData, Input, Output, Error;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessInformation
        {
            public IntPtr Process, Thread;
            public int ProcessId, ThreadId;
        }
    }
}
