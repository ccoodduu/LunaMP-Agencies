using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Server
{
    /// <summary>
    /// The process that the host started. It runs the server as a child in the same console and starts it again when it asks for that.
    /// All stores of the server are static, so only a new process is sure to know nothing of the old universe, and nothing can write a
    /// late file into the new one. A terminal, a service or a container sees one process all the time.
    /// </summary>
    internal static class Supervisor
    {
        public const string Option = "--supervisor";
        /// <summary>In the child: the server asked to be started again, the host did not start it.</summary>
        public const string RestartOption = "--restarted";
        public const string StopCommand = "/stopserver";
        /// <summary>The child ends with this exit code when it wants to be started again.</summary>
        public const int RestartExitCode = 75;
        private static readonly TimeSpan PatienceAtTheEnd = TimeSpan.FromSeconds(10);

        /// <summary>In the child: the process that watches over it, or 0.</summary>
        public static int ProcessId { get; set; }
        public static bool IsPresent => ProcessId != 0;
        /// <summary>In the child: what the host types, as this class passes it on.</summary>
        public static TextReader Input { get; } = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));

        private static readonly object ChildLock = new object();
        private static Process _child;
        private static DateTime? _stopping;

        /// <summary>Returns the exit code of the server. The second arguments are for all starts after the first.</summary>
        public static int Run(IReadOnlyCollection<string> arguments, IReadOnlyCollection<string> argumentsAfterRestart)
        {
            // Otherwise the console only passes on the letters of its code page
            if (OperatingSystem.IsWindows() && !Console.IsInputRedirected) Console.InputEncoding = Encoding.Unicode;
            using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, Stop);
            using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Stop);
            using var hangUp = PosixSignalRegistration.Create(PosixSignal.SIGHUP, Stop);
            lock (ChildLock)
            {
                if (_stopping != null) return 0;
                StartChild(arguments);
            }
            new Thread(PassOnWhatIsTyped) { IsBackground = true }.Start();
            while (true)
            {
                _child.WaitForExit();
                lock (ChildLock)
                {
                    if (_child.ExitCode != RestartExitCode || _stopping != null) return _child.ExitCode == RestartExitCode ? 0 : _child.ExitCode;
                    _child.Dispose();
                    StartChild(argumentsAfterRestart.Append(RestartOption));
                }
            }
        }

        private static void StartChild(IEnumerable<string> arguments)
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = false, RedirectStandardInput = true, StandardInputEncoding = new UTF8Encoding(false)
            };
            if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet") start.ArgumentList.Add(typeof(Supervisor).Assembly.Location);
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            start.ArgumentList.Add(Option);
            start.ArgumentList.Add(Environment.ProcessId.ToString());
            _child = Process.Start(start) ?? throw new InvalidOperationException("The server did not start.");
        }

        private static void PassOnWhatIsTyped()
        {
            // The pipe stays open at the end of the input: its end tells the child that this process is gone.
            try
            {
                while (Console.ReadLine() is { } line) Tell(line);
            }
            catch (IOException)
            {
                // Somebody closed the terminal, and the signal for that ends the server
            }
        }

        private static void Tell(string line)
        {
            lock (ChildLock)
            {
                if (_child == null) return;
                try
                {
                    _child.StandardInput.WriteLine(line);
                    _child.StandardInput.Flush();
                }
                catch (IOException)
                {
                    // It is ending
                }
            }
        }

        /// <summary>
        /// In a terminal the child gets the signal too, but a service or a container sends it only to this process.
        /// </summary>
        private static void Stop(PosixSignalContext context)
        {
            context.Cancel = true;
            if (_stopping == null)
            {
                _stopping = DateTime.UtcNow;
                Tell(StopCommand);
            }
            else if (DateTime.UtcNow - _stopping > PatienceAtTheEnd) _child.Kill();

            // Windows ends the process as soon as this returns when somebody closed the window.
            if (OperatingSystem.IsWindows() && context.Signal != PosixSignal.SIGINT) _child.WaitForExit();
        }
    }
}
