using HeadlessTest.Infrastructure;
using LmpCommon.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// The process that the host starts only watches over the server. What it is told has to reach the server: a signal from a service,
/// a container or a terminal, and the wish to start again.
/// </summary>
[TestClass]
[DoNotParallelize]
public class SupervisorTest
{
    public TestContext TestContext { get; set; }

    [DataTestMethod]
    [DataRow("TERM", 15)]
    [DataRow("INT", 2)]
    [DataRow("HUP", 1)]
    public async Task ASignalSavesTheUniverseAndEndsTheServerAsync(string signal, int number)
    {
        if (OperatingSystem.IsWindows()) Assert.Inconclusive("Windows has no signals");
        if (IsIgnored(number)) Assert.Inconclusive($"These tests were started so that they and the server ignore SIG{signal}, for example with nohup");
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var player = new BotClient("Player", "player-" + Guid.NewGuid().ToString("N"));
        await using var watcher = new BotClient("Watcher", "watcher-" + Guid.NewGuid().ToString("N"));
        var file = await UploadVesselAsync(server, player, watcher, token);

        foreach (var bot in new[] { player, watcher }) bot.ArmExpectedDisconnect(reason => reason.Contains("shutting down", StringComparison.Ordinal));
        Assert.AreEqual(0, await server.StopWithSignalAsync(signal, token));
        await player.WaitForDisconnectAsync(token);
        Assert.IsTrue(File.Exists(file), "the vessel is lost");
    }

    [TestMethod]
    public async Task ASignalWhileTheServerStartsEndsItAsync()
    {
        if (OperatingSystem.IsWindows()) Assert.Inconclusive("Windows has no signals");
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        await using var server = await ServerProcess.StartAsync(TestContext, deadline.Token, settings => settings.GameMode = GameMode.Sandbox);
        await server.StartAgainAsync(deadline.Token, "Luna Server version");
        Assert.AreEqual(0, await server.StopWithSignalAsync("TERM", deadline.Token));
    }

    /// <summary>Nobody can write to a terminal that is gone, and the server writes a lot while it ends.</summary>
    [TestMethod]
    public async Task AClosedTerminalSavesTheUniverseAndEndsTheServerAsync()
    {
        if (!OperatingSystem.IsLinux()) Assert.Inconclusive("The test needs the command \"script\" of Linux");
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await server.StartAgainInTerminalAsync(token);
        await using var player = new BotClient("Player", "player-" + Guid.NewGuid().ToString("N"));
        await using var watcher = new BotClient("Watcher", "watcher-" + Guid.NewGuid().ToString("N"));
        var file = await UploadVesselAsync(server, player, watcher, token);

        foreach (var bot in new[] { player, watcher }) bot.ArmExpectedDisconnect(_ => true);
        Assert.IsTrue(await server.CloseTerminalAsync(token), "the server goes on without a terminal");
        Assert.IsTrue(File.Exists(file), "the vessel is lost");
    }

    [TestMethod]
    public async Task RestartServerSavesAndStartsAgainAlsoTwiceAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var player = new BotClient("Player", "player-" + Guid.NewGuid().ToString("N"));
        await using var watcher = new BotClient("Watcher", "watcher-" + Guid.NewGuid().ToString("N"));
        Assert.AreEqual(1, server.UpdateChecks, "a start by the host may install a new build");
        for (var i = 0; i < 2; i++)
        {
            var file = await UploadVesselAsync(server, player, watcher, token);
            foreach (var bot in new[] { player, watcher }) bot.ArmExpectedDisconnect(reason => reason.Contains("restarting", StringComparison.Ordinal));
            await server.TypeAsync("/restartserver", "All systems up and running", token);
            await player.WaitForDisconnectAsync(token);
            await watcher.WaitForDisconnectAsync(token);

            var vessel = Guid.Parse(Path.GetFileNameWithoutExtension(file));
            await player.ConnectAsync(server.Port, token);
            player.RequestVessels();
            await player.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == vessel, token);
            await player.DisconnectForReconnectAsync(token);
        }

        Assert.AreEqual(1, server.UpdateChecks, "a restart must not, because the players have the old one");

        if (!OperatingSystem.IsWindows()) Assert.AreEqual(0, await server.StopWithSignalAsync("TERM", token), "the signal does not reach the server that was started again");
    }

    /// <summary>A program ignores what the one that started it ignored.</summary>
    private static bool IsIgnored(int signal)
    {
        const string Mask = "SigIgn:";
        var line = File.Exists("/proc/self/status") ? File.ReadLines("/proc/self/status").FirstOrDefault(l => l.StartsWith(Mask, StringComparison.Ordinal)) : null;
        return line != null && (Convert.ToUInt64(line.Substring(Mask.Length).Trim(), 16) >> (signal - 1) & 1) == 1;
    }

    /// <summary>Both join, one brings a vessel. Returns the file in which it will be saved.</summary>
    private static async Task<string> UploadVesselAsync(ServerProcess server, BotClient player, BotClient watcher, CancellationToken token)
    {
        await player.ConnectAsync(server.Port, token);
        await watcher.ConnectAsync(server.Port, token);
        var vessel = Guid.NewGuid();
        player.UploadVessel(vessel, AgencyVesselOwnershipTest.FixtureVessel(vessel, "Station", 1001));
        await watcher.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == vessel, token);
        var file = Path.Combine(server.Root, "Universe", "Vessels", vessel + ".txt");
        Assert.IsFalse(File.Exists(file), "the vessel is saved already, so this proves nothing");
        return file;
    }
}
