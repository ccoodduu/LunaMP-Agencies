using HeadlessTest.Infrastructure;
using LmpCommon.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// A server in a container or a service is stopped with SIGTERM, a server in a terminal with SIGINT (Ctrl+C). Both must save
/// what happened since the last save, which is up to 30 seconds old, and tell the players.
/// </summary>
[TestClass]
[DoNotParallelize]
public class StopTest
{
    public TestContext TestContext { get; set; }

    [DataTestMethod]
    [DataRow("TERM")]
    [DataRow("INT")]
    public async Task ASignalSavesTheUniverseAndEndsTheServerAsync(string signal)
    {
        if (OperatingSystem.IsWindows()) Assert.Inconclusive("Windows has no signals");
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var player = new BotClient("Player", "player-" + Guid.NewGuid().ToString("N"));
        await using var watcher = new BotClient("Watcher", "watcher-" + Guid.NewGuid().ToString("N"));
        await player.ConnectAsync(server.Port, token);
        await watcher.ConnectAsync(server.Port, token);
        var vessel = Guid.NewGuid();
        player.UploadVessel(vessel, AgencyVesselOwnershipTest.FixtureVessel(vessel, "Station", 1001));
        await watcher.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == vessel, token);
        var file = Path.Combine(server.Root, "Universe", "Vessels", vessel + ".txt");
        Assert.IsFalse(File.Exists(file), "the vessel was saved before the stop, so this test proves nothing");

        foreach (var bot in new[] { player, watcher }) bot.ArmExpectedDisconnect(reason => reason.Contains("shutting down", StringComparison.Ordinal));
        Assert.AreEqual(0, await server.StopWithSignalAsync(signal, token));
        await player.WaitForDisconnectAsync(token);
        Assert.IsTrue(File.Exists(file));

        await server.StartAgainAsync(null, token);
        await player.ConnectAsync(server.Port, token);
        player.RequestVessels();
        await player.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == vessel, token);
    }
}
