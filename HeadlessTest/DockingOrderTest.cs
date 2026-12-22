using HeadlessTest.Infrastructure;
using LmpCommon.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// A client needs the docked vessel for the coupling itself, so the other players must hear of the coupling before that
/// vessel is removed.
/// </summary>
[TestClass]
[DoNotParallelize]
public class DockingOrderTest
{
    public TestContext TestContext { get; set; }

    [TestMethod]
    public async Task OtherPlayersGetTheCouplingBeforeTheRemovalAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var host = new BotClient("Host", "host-" + Guid.NewGuid().ToString("N"));
        await using var guest = new BotClient("Guest", "guest-" + Guid.NewGuid().ToString("N"));
        await host.ConnectAsync(server.Port, token);
        await guest.ConnectAsync(server.Port, token);
        Guid station = Guid.NewGuid(), ship = Guid.NewGuid();
        host.UploadVessel(station, AgencyVesselOwnershipTest.FixtureVessel(station, "Station", 1001));
        await guest.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == station, token);
        guest.UploadVessel(ship, AgencyVesselOwnershipTest.FixtureVessel(ship, "Ship", 2001));
        await host.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == ship, token);

        guest.CompleteDock(Guid.Empty, Guid.Empty, station, 1001, ship, 2001, "");
        await guest.WaitForAsync<VesselRemoveSnapshot>(s => s.VesselId == ship, token);
        while (!host.Unread.OfType<VesselRemoveSnapshot>().Any()) await Task.Delay(50, token);

        CollectionAssert.AreEqual(new[] { "couple", "remove" }, host.Unread
            .Select(s => s is VesselCoupleSnapshot c && c.CoupledVesselId == ship ? "couple" : s is VesselRemoveSnapshot r && r.VesselId == ship ? "remove" : null)
            .Where(kind => kind != null).ToArray());
    }
}
