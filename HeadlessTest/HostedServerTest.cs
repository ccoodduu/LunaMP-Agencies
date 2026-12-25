using HeadlessTest.Infrastructure;
using LmpCommon.Hosting;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// A server that the game started, see docs/design/host-from-game.md
/// </summary>
[TestClass]
public sealed class HostedServerTest
{
    public TestContext TestContext { get; set; }

    [TestMethod, Timeout(90000)]
    public async Task TheGameFindsItsServerAndStopsIt()
    {
        await using var other = await ServerProcess.StartAsync(TestContext);
        Assert.AreEqual(("", other.Port, true), Describe(await FindReady(new ServerFolder(other.Root))), "a server that somebody started by hand");

        var root = Path.Combine(Path.GetTempPath(), "LMPHosted_" + Guid.NewGuid().ToString("N"));
        CopySettings(other.Root, root, other.Port + 1);
        var folder = new ServerFolder(root);
        var started = new List<Process>();
        Process Start(string start)
        {
            started.Add(StartServer(root, start));
            return started.Last();
        }

        try
        {
            var server = Start("first");
            var found = await FindReady(folder);
            Assert.AreEqual(("a game", other.Port + 1, true), Describe(found));

            var second = Start("second");
            await second.WaitForExitAsync();
            StringAssert.Contains(await second.StandardOutput.ReadToEndAsync(), "Another server already runs in");

            Assert.AreEqual("first", folder.Find().Start);
            var universe = Path.Combine(root, "Universe", "Scenarios");
            foreach (var scenario in Directory.GetFiles(universe)) File.Delete(scenario);
            folder.AskToStop("second");
            await Task.Delay(1500);
            Assert.IsFalse(server.HasExited, "that was not for this server");
            folder.AskToStop("first");
            await server.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
            Assert.IsNull(folder.Find());
            Assert.AreNotEqual(0, Directory.GetFiles(universe).Length, "it saves before it ends");

            var again = Start("third");
            await FindReady(folder, "third");
            folder.AskToStop("third");
            await again.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
        }
        finally
        {
            // Such a server goes on without the game that started it, and so without a test that failed.
            foreach (var process in started)
            {
                process.Kill(true);
                await process.WaitForExitAsync();
                process.Dispose();
            }

            Directory.Delete(root, true);
        }
    }

    private static (string, int, bool) Describe(RunningServer server) => (server.Game, server.Port, server.Ready);

    /// <summary>
    /// For a moment the folder still says what the server before it wrote. So a game waits for the start that it asked for, see HostSystem.
    /// </summary>
    private static async Task<RunningServer> FindReady(ServerFolder folder, string start = null)
    {
        for (var i = 0; i < 300; i++, await Task.Delay(100))
            if (folder.Find() is { Ready: true } server && (start == null || server.Start == start)) return server;
        throw new TimeoutException("The server is not ready: " + string.Join(Environment.NewLine, folder.FatalLines(20, DateTime.MinValue)));
    }

    private static void CopySettings(string from, string to, int port)
    {
        Directory.CreateDirectory(Path.Combine(to, "Config"));
        foreach (var file in Directory.GetFiles(Path.Combine(from, "Config"), "*Settings.xml"))
            File.Copy(file, Path.Combine(to, "Config", Path.GetFileName(file)));
        var connection = Path.Combine(to, "Config", "ConnectionSettings.xml");
        File.WriteAllText(connection, File.ReadAllText(connection).Replace($"<Port>{port - 1}<", $"<Port>{port}<"));
    }

    private static Process StartServer(string root, string start)
    {
        var server = Path.Combine(AppContext.BaseDirectory, "server", "Server.dll");
        var info = new ProcessStartInfo(Environment.ProcessPath!, new[] { server, "--data-directory", root })
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, WorkingDirectory = Path.GetDirectoryName(server)!
        };
        info.Environment[ServerFolder.GameVariable] = "a game";
        info.Environment[ServerFolder.StartVariable] = start;
        return Process.Start(info)!;
    }
}
