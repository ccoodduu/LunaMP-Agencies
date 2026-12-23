using LmpCommon.Enums;
using LmpCommon.Xml;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Settings.Definition;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest.Infrastructure
{
    /// <summary>Owns one isolated real server. No live configuration or universe is copied.</summary>
    internal sealed class ServerProcess : IAsyncDisposable
    {
        private readonly TestContext _context;
        private readonly Queue<string> _tail = new Queue<string>();
        private const string Ready = "All systems up and running.";
        private string _expected = Ready;
        private int _lines;
        private bool _inTerminal;
        private readonly object _tailLock = new object();
        private readonly CancellationTokenSource _drainCancellation = new CancellationTokenSource();
        private TaskCompletionSource<bool> _ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly string _artifacts;
        private Process _process;
        private Task _stdout = Task.CompletedTask;
        private Task _stderr = Task.CompletedTask;
        private bool _disposed;
        public int Port { get; private set; }
        public int WebPort { get; private set; }
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "LMPHeadless_" + Guid.NewGuid().ToString("N"));
        public string LogTail { get { lock (_tailLock) return string.Join(Environment.NewLine, _tail); } }

        private ServerProcess(TestContext context)
        {
            _context = context;
            _artifacts = Path.Combine(context.TestRunResultsDirectory ?? Path.Combine(Path.GetTempPath(), "LMPHeadlessResults"), "headless-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_artifacts);
        }

        public static async Task<ServerProcess> StartAsync(TestContext context, CancellationToken cancellationToken = default, Action<GeneralSettingsDefinition> configureGeneral = null, string preset = null, Action<ServerProcess> configure = null)
        {
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                var server = new ServerProcess(context);
                try
                {
                    await server.StartCoreAsync(cancellationToken, configureGeneral, preset, configure);
                    return server;
                }
                catch (Exception e)
                {
                    var collision = server.LogTail.Contains($"Port {server.Port} is already in use", StringComparison.Ordinal)
                        || server.LogTail.Contains("SocketException (10048)", StringComparison.Ordinal);
                    try { await server.DisposeAsync(); }
                    catch (Exception cleanup) { context.WriteLine("Startup cleanup failed: " + cleanup); throw new AggregateException(e, cleanup); }
                    if (!collision || attempt == 3 || cancellationToken.IsCancellationRequested)
                        throw new InvalidOperationException("Isolated server startup failed. " + server.LogTail, e);
                    context.WriteLine($"Verified port collision on attempt {attempt}; retrying with a fresh port and root.");
                }
            }
            throw new InvalidOperationException("Server startup attempts exhausted.");
        }

        private async Task StartCoreAsync(CancellationToken cancellationToken, Action<GeneralSettingsDefinition> configureGeneral, string preset, Action<ServerProcess> configure)
        {
            var runtime = Path.Combine(AppContext.BaseDirectory, "server");
            var entry = Path.Combine(runtime, "Server.dll");
            if (!File.Exists(entry) || !File.Exists(Path.Combine(runtime, "Server.runtimeconfig.json")) || !File.Exists(Path.Combine(runtime, "Server.deps.json")))
                throw new FileNotFoundException("Server runtime staging is incomplete. Build HeadlessTest before running with --no-build.", entry);
            Directory.CreateDirectory(Root);
            Directory.CreateDirectory(Path.Combine(Root, "Config"));
            using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
            {
                socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
                Port = ((IPEndPoint)socket.LocalEndPoint).Port;
            }
            using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
            {
                socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
                WebPort = ((IPEndPoint)socket.LocalEndPoint).Port;
            }
            WriteSettings("ConnectionSettings.xml", new ConnectionSettingsDefinition { ListenAddress = "127.0.0.1", Port = Port, Upnp = false });
            var general = new GeneralSettingsDefinition { ServerName = "Headless isolated test", GameMode = GameMode.Career, MaxPlayers = 8, Password = "", AdminPassword = "", ModControl = false, AutoDekessler = 0, AutoNuke = 0 };
            configureGeneral?.Invoke(general);
            WriteSettings("GeneralSettings.xml", general);
            WriteSettings("MasterServerSettings.xml", new MasterServerSettingsDefinition { RegisterWithMasterServer = false });
            WriteSettings("WebsiteSettings.xml", new WebsiteSettingsDefinition { EnableWebsite = false });
            WriteSettings("DebugSettings.xml", new DebugSettingsDefinition { VerboseDiagnostics = true, CustomMasterServer = "127.0.0.1:9" });
            configure?.Invoke(this);
            await RunAsync(cancellationToken, preset);
        }

        public async Task SendCommandAsync(string command, CancellationToken cancellationToken)
        {
            await _process.StandardInput.WriteLineAsync(command.AsMemory(), cancellationToken);
            await _process.StandardInput.FlushAsync(cancellationToken);
        }

        /// <summary>
        /// Ends the server after it saved everything, and starts it again with the same universe and settings.
        /// </summary>
        public async Task RestartAsync(string preset, CancellationToken cancellationToken)
        {
            await SendCommandAsync("/backup now", cancellationToken);
            await WaitForLogAsync("Manual backup completed", cancellationToken);
            await KillAsync(cancellationToken);
            await RunAsync(cancellationToken, preset);
        }

        public async Task WaitForLogAsync(string text, CancellationToken cancellationToken)
        {
            while (!LogTail.Contains(text, StringComparison.Ordinal))
            {
                ThrowIfExited();
                await Task.Delay(50, cancellationToken);
            }
        }

        /// <summary>Types a command and waits for a line of its answer.</summary>
        public async Task<string> TypeAsync(string command, string answer, CancellationToken cancellationToken)
        {
            var before = Lines;
            await _process.StandardInput.WriteLineAsync(command);
            await _process.StandardInput.FlushAsync(cancellationToken);
            return await WaitForLineAsync(answer, before, cancellationToken);
        }

        /// <summary>How many of the last starts have looked for a new build to install.</summary>
        public int UpdateChecks => Regex.Matches(LogTail, "Agencies update (available|check)|for an agencies update").Count;

        public int Lines { get { lock (_tailLock) return _lines; } }

        /// <summary>Waits until the server can be joined again, after it had written this many lines.</summary>
        public Task WaitForRestartAsync(int linesBefore, CancellationToken cancellationToken) => WaitForLineAsync(Ready, linesBefore, cancellationToken);

        private async Task<string> WaitForLineAsync(string answer, int before, CancellationToken cancellationToken)
        {
            while (true)
            {
                ThrowIfExited();
                lock (_tailLock)
                {
                    var found = _tail.TakeLast(_lines - before).FirstOrDefault(l => l.Contains(answer, StringComparison.Ordinal));
                    if (found != null) return found;
                }
                await Task.Delay(20, cancellationToken);
            }
        }

        /// <summary>Goes back to a restore point and waits until the server can be joined again.</summary>
        public Task GoBackAsync(string point, CancellationToken cancellationToken) => TypeAsync("/goback " + point, Ready, cancellationToken);

        /// <summary>Kills the server without any warning and starts it again, for example with other files.</summary>
        public async Task StartAgainAsync(CancellationToken cancellationToken, string answer = Ready, params string[] options)
        {
            await KillAsync(cancellationToken);
            _expected = answer;
            await RunAsync(cancellationToken, null, options);
        }

        /// <summary>
        /// Asks the server to end the way "docker stop", systemd and a reboot do, and returns its exit code. Only the process that was started
        /// hears of it.
        /// </summary>
        public async Task<int> StopWithSignalAsync(string signal, CancellationToken cancellationToken)
        {
            using (var kill = Process.Start("kill", $"-s {signal} {_process.Id}")) await kill.WaitForExitAsync(cancellationToken);
            return await WaitForExitAsync(cancellationToken);
        }

        public async Task<int> WaitForExitAsync(CancellationToken cancellationToken)
        {
            await _process.WaitForExitAsync(cancellationToken).WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
            return _process.ExitCode;
        }

        /// <summary>
        /// Starts the server again and kills it, and not the process that watches over it, as soon as this is true.
        /// </summary>
        public async Task KillWhenAsync(Func<bool> now, CancellationToken cancellationToken)
        {
            await StartAgainAsync(cancellationToken, "Luna Server version");
            var server = (await ProcessIdsAsync(cancellationToken)).Except(new[] { _process.Id }).Select(Process.GetProcessById).Single();
            await Task.Run(() =>
            {
                while (!now() && !server.HasExited) cancellationToken.ThrowIfCancellationRequested();
                server.Kill();
            }, cancellationToken);
            await WaitForExitAsync(cancellationToken);
        }

        /// <summary>Kills the server and starts it again in a terminal of its own.</summary>
        public Task StartAgainInTerminalAsync(CancellationToken cancellationToken)
        {
            _inTerminal = true;
            return StartAgainAsync(cancellationToken);
        }

        /// <summary>Closes the terminal, as somebody does who closes its window. Returns whether every process of the server ends by itself.</summary>
        public async Task<bool> CloseTerminalAsync(CancellationToken cancellationToken)
        {
            _process.Kill();
            await _process.WaitForExitAsync(cancellationToken);
            for (var i = 0; i < 100; i++)
            {
                if ((await ProcessIdsAsync(cancellationToken)).Length == 0) return true;
                await Task.Delay(200, cancellationToken);
            }

            foreach (var id in await ProcessIdsAsync(cancellationToken)) Process.GetProcessById(id).Kill();
            return false;
        }

        /// <summary>All processes of this server. Only they have its folder on their command line.</summary>
        private async Task<int[]> ProcessIdsAsync(CancellationToken cancellationToken)
        {
            using var find = Process.Start(new ProcessStartInfo("pgrep", $"-f {Root}") { RedirectStandardOutput = true });
            var found = await find.StandardOutput.ReadToEndAsync(cancellationToken);
            await find.WaitForExitAsync(cancellationToken);
            return found.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
        }

        public async Task KillAsync(CancellationToken cancellationToken)
        {
            if (!_process.HasExited) _process.Kill(entireProcessTree: true);
            await _process.WaitForExitAsync(cancellationToken);
            await Task.WhenAll(_stdout, _stderr).WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
            lock (_tailLock) _tail.Clear();
            _ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        private async Task RunAsync(CancellationToken cancellationToken, string preset, params string[] options)
        {
            var runtime = Path.Combine(AppContext.BaseDirectory, "server");
            var start = new ProcessStartInfo(ResolveDotnetHost())
            {
                WorkingDirectory = runtime, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true
            };
            start.ArgumentList.Add(Path.Combine(runtime, "Server.dll"));
            start.ArgumentList.Add("--data-directory");
            start.ArgumentList.Add(Root);
            if (preset != null)
            {
                start.ArgumentList.Add("--preset");
                start.ArgumentList.Add(preset);
            }
            foreach (var option in options) start.ArgumentList.Add(option);
            if (_inTerminal)
            {
                var command = string.Join(' ', start.ArgumentList.Prepend(start.FileName).Select(a => $"'{a}'"));
                start.FileName = "script";
                start.ArgumentList.Clear();
                foreach (var argument in new[] { "-qfc", command, "/dev/null" }) start.ArgumentList.Add(argument);
            }
            _process = Process.Start(start) ?? throw new InvalidOperationException("Could not start isolated server process.");
            _context.WriteLine($"Server pid={_process.Id} root={Root} port={Port} artifacts={_artifacts}");
            _stdout = DrainAsync(_process.StandardOutput, "stdout");
            _stderr = DrainAsync(_process.StandardError, "stderr");
            var exit = _process.WaitForExitAsync(cancellationToken);
            var completed = await Task.WhenAny(_ready.Task, exit, _stdout, _stderr).WaitAsync(TimeSpan.FromSeconds(35), cancellationToken);
            if (completed != _ready.Task) await Task.WhenAll(_stdout, _stderr).WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
            if (!_ready.Task.IsCompleted || _expected == Ready) ThrowIfExited();
            if (!_ready.Task.IsCompleted) throw new InvalidOperationException("Server output closed before readiness." + Environment.NewLine + LogTail);
        }

        public void WriteSettings(string filename, object settings)
            => LunaXmlSerializer.WriteToXmlFile(settings, Path.Combine(Root, "Config", filename));

        private async Task DrainAsync(StreamReader reader, string stream)
        {
            using var writer = new StreamWriter(Path.Combine(_artifacts, stream + ".log"), append: true) { AutoFlush = true };
            var written = 0;
            while (true)
            {
                var line = await reader.ReadLineAsync(_drainCancellation.Token);
                if (line == null) break;
                if (line.Length > 4096) line = line.Substring(0, 4096) + " [truncated]";
                lock (_tailLock)
                {
                    _tail.Enqueue(stream + ": " + line);
                    _lines++;
                    while (_tail.Count > 200) _tail.Dequeue();
                }
                if (written < 2 * 1024 * 1024)
                {
                    await writer.WriteLineAsync(line);
                    written += line.Length + 1;
                    if (written >= 2 * 1024 * 1024) await writer.WriteLineAsync("[capture limit reached; continuing to drain]");
                }
                if (line.Contains(_expected, StringComparison.Ordinal)) _ready.TrySetResult(true);
            }
        }

        public void ThrowIfExited()
        {
            if (_process == null || _process.HasExited)
                throw new InvalidOperationException($"Isolated server exited (code={(_process?.HasExited == true ? _process.ExitCode : -1)}).{Environment.NewLine}{LogTail}");
            if (_stdout.IsFaulted || _stderr.IsFaulted)
                throw new InvalidOperationException("Server log capture failed.", _stdout.Exception ?? _stderr.Exception);
        }

        public void AttachTranscript(string name, string content)
        {
            var filename = Path.GetFileName(name);
            if (string.IsNullOrWhiteSpace(filename)) throw new ArgumentException("Transcript filename required.", nameof(name));
            var path = Path.Combine(_artifacts, filename);
            File.WriteAllText(path, content ?? "");
            _context.AddResultFile(path);
        }

        public async ValueTask DisposeAsync()
        {
            if (_disposed) return;
            _disposed = true;
            var errors = new List<Exception>();
            var exited = _process == null;
            try
            {
                if (_process != null)
                {
                    if (!_process.HasExited) _process.Kill(entireProcessTree: true);
                    await _process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
                    exited = true;
                    await Task.WhenAll(_stdout, _stderr).WaitAsync(TimeSpan.FromSeconds(5));
                }
            }
            catch (Exception e) { errors.Add(e); }
            finally
            {
                _drainCancellation.Cancel();
                try { await Task.WhenAll(_stdout, _stderr).WaitAsync(TimeSpan.FromSeconds(3)); }
                catch (OperationCanceledException) { /* Our drain cancellation is deliberate. */ }
                catch (Exception e) { errors.Add(e); }
                _process?.Dispose();
                try
                {
                    foreach (var path in Directory.GetFiles(_artifacts)) _context.AddResultFile(path);
                    _context.WriteLine("Server tail:" + Environment.NewLine + LogTail);
                    // Root is a fresh fixture-owned GUID path; attachments are outside it.
                    // Preserve the root if process exit was not confirmed, rather than masking
                    // the termination failure with locked-file deletion errors.
                    if (exited && Directory.Exists(Root)) Directory.Delete(Root, true);
                    else if (!exited) _context.WriteLine("Server exit unconfirmed; retained root: " + Root);
                }
                catch (Exception e) { errors.Add(e); }
                _drainCancellation.Dispose();
            }
            if (errors.Count > 0) throw new AggregateException("Isolated server cleanup failed.", errors);
        }

        private static string ResolveDotnetHost()
        {
            var explicitHost = Environment.GetEnvironmentVariable("LMP_TEST_DOTNET");
            if (!string.IsNullOrWhiteSpace(explicitHost))
            {
                if (!Path.IsPathFullyQualified(explicitHost) || !File.Exists(explicitHost))
                    throw new FileNotFoundException("LMP_TEST_DOTNET must name an existing absolute .NET 10 dotnet host path.", explicitHost);
                return explicitHost;
            }
            var runtime = new DirectoryInfo(RuntimeEnvironment.GetRuntimeDirectory());
            var installation = runtime.Parent?.Parent?.Parent;
            var host = installation == null ? null : Path.Combine(installation.FullName, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
            if (host != null && File.Exists(host)) return host;
            throw new FileNotFoundException("Cannot resolve the current .NET 10 host. Set LMP_TEST_DOTNET to its absolute executable path.");
        }
    }
}
