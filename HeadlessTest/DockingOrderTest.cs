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
        guest.UploadVessel(station, AgencyVesselOwnershipTest.FixtureVessel(station, "Docked", 1001, 2001));
        await guest.WaitForAsync<VesselRemoveSnapshot>(s => s.VesselId == ship, token);
        while (!host.Unread.OfType<VesselRemoveSnapshot>().Any()) await Task.Delay(50, token);

        CollectionAssert.AreEqual(new[] { "couple", "remove" }, host.Unread
            .Select(s => s is VesselCoupleSnapshot c && c.CoupledVesselId == ship ? "couple" : s is VesselRemoveSnapshot r && r.VesselId == ship ? "remove" : null)
            .Where(kind => kind != null).ToArray());
    }

    [TestMethod]
    public async Task NoVesselIsLostWhenTheConnectionEndsBeforeTheMergedVesselCameAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var host = new BotClient("Host", "host-" + Guid.NewGuid().ToString("N"));
        await using var guest = new BotClient("Guest", "guest-" + Guid.NewGuid().ToString("N"));
        await host.ConnectAsync(server.Port, token);
        await guest.ConnectAsync(server.Port, token);
        Guid rover = Guid.NewGuid(), kerbal = Guid.NewGuid();
        host.UploadVessel(rover, AgencyVesselOwnershipTest.FixtureVessel(rover, "Rover", 1001));
        await guest.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == rover, token);
        guest.UploadVessel(kerbal, AgencyVesselOwnershipTest.FixtureVessel(kerbal, "Kerbal", 2001));
        await host.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == kerbal, token);

        guest.CompleteDock(Guid.Empty, Guid.Empty, rover, 1001, kerbal, 2001, "");
        guest.RemoveVessel(kerbal);
        await host.WaitForAsync<VesselCoupleSnapshot>(s => s.CoupledVesselId == kerbal, token);
        await guest.DisconnectForReconnectAsync(token);

        // The host's game had taken the kerbal away because of the coupling.
        await host.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == rover, token);
        await host.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == kerbal, token);
        Assert.IsFalse(host.Unread.OfType<VesselRemoveSnapshot>().Any());
        await guest.ConnectAsync(server.Port, token);
        guest.RequestVessels();
        await guest.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == kerbal, token);
    }

    [TestMethod]
    public async Task ALateCopyOfTheOtherPlayerDoesNotUndoWhatThePilotDidAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var pilot = new BotClient("Pilot", "pilot-" + Guid.NewGuid().ToString("N"));
        await using var passenger = new BotClient("Passenger", "passenger-" + Guid.NewGuid().ToString("N"));
        await pilot.ConnectAsync(server.Port, token);
        await passenger.ConnectAsync(server.Port, token);
        Guid station = Guid.NewGuid(), ship = Guid.NewGuid();
        string Docked(uint seat) => AgencyVesselOwnershipTest.FixtureVessel(station, "Docked", 1001, 2001)
            .Replace($"uid = {seat}\n", $"uid = {seat}\ncrew = Bill Kerman\n");

        pilot.UploadVessel(station, AgencyVesselOwnershipTest.FixtureVessel(station, "Station", 1001));
        await passenger.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == station, token);
        pilot.AcquireControl(station, true);
        await passenger.WaitForAsync<ControlSnapshot>(s => s.VesselId == station && s.Player == pilot.Name && s.Granted, token);
        passenger.UploadVessel(ship, AgencyVesselOwnershipTest.FixtureVessel(ship, "Ship", 2001));
        await pilot.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == ship, token);
        passenger.CompleteDock(Guid.Empty, Guid.Empty, station, 1001, ship, 2001, "");
        // The first copy counts, also from the passenger. It brings the parts of the other vessel.
        passenger.UploadVessel(station, Docked(seat: 1001));
        await pilot.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == station && s.Text.Contains("uid = 2001"), token);

        pilot.UploadVessel(station, Docked(seat: 2001));
        await passenger.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == station, token);
        passenger.UploadVessel(station, Docked(seat: 1001));
        // This one goes the same way after it, so the server has seen the late copy when it arrives.
        var marker = Guid.NewGuid();
        passenger.UploadVessel(marker, AgencyVesselOwnershipTest.FixtureVessel(marker, "Marker", 3001));
        while (!pilot.Unread.OfType<VesselProtoSnapshot>().Any(s => s.VesselId == marker)) await Task.Delay(50, token);

        Assert.IsFalse(pilot.Unread.OfType<VesselProtoSnapshot>().Any(s => s.VesselId == station));
        pilot.RequestVessels();
        var stored = await pilot.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == station, token);
        StringAssert.Contains(stored.Text.Replace("\r", "").Replace("\t", ""), "uid = 2001\ncrew = Bill Kerman");
    }
}
