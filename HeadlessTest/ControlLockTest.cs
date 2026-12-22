using HeadlessTest.Infrastructure;
using LmpCommon.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// A player controls one vessel at a time. When somebody goes on EVA, the others must hear that nobody controls the vessel any
/// more, also when the new lock arrives before the release of the old one. Otherwise nobody can take that vessel.
/// </summary>
[TestClass]
[DoNotParallelize]
public class ControlLockTest
{
    public TestContext TestContext { get; set; }

    [TestMethod]
    public async Task TakingAnotherVesselReleasesTheFirstForEverybodyAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var pilot = new BotClient("Pilot", "pilot-" + Guid.NewGuid().ToString("N"));
        await using var other = new BotClient("Other", "other-" + Guid.NewGuid().ToString("N"));
        await pilot.ConnectAsync(server.Port, token);
        await other.ConnectAsync(server.Port, token);
        Guid station = Guid.NewGuid(), kerbal = Guid.NewGuid();

        pilot.AcquireControl(station);
        await other.WaitForAsync<ControlSnapshot>(s => s.VesselId == station && s.Granted, token);
        pilot.AcquireControl(kerbal);
        await other.WaitForAsync<ControlSnapshot>(s => s.VesselId == station && !s.Granted && s.Player == pilot.Name, token);
        await other.WaitForAsync<ControlSnapshot>(s => s.VesselId == kerbal && s.Granted, token);
    }
}
