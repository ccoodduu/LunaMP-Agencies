using HeadlessTest.Infrastructure;
using LmpCommon.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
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

    /// <param name="isNew">The kerbal has just left the seat and sits down again. The game sends the coupling faster than the kerbal.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task NoVesselIsLostWhenTheConnectionEndsBeforeTheMergedVesselCameAsync(bool isNew)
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
        void SendKerbal() => guest.UploadVessel(kerbal, AgencyVesselOwnershipTest.FixtureVessel(kerbal, "Kerbal", 2001));
        if (!isNew)
        {
            SendKerbal();
            await host.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == kerbal, token);
        }

        guest.CompleteDock(Guid.Empty, Guid.Empty, rover, 1001, kerbal, 2001, "");
        if (isNew) SendKerbal();
        guest.RemoveCoupledVessel(kerbal);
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

    /// <summary>
    /// The kerbal climbs in before the player hears that the vessel docked, and the game sends the vessel as it knows it.
    /// </summary>
    [TestMethod]
    public async Task AKerbalWhoBoardsAVesselThatJustDockedBringsNoSecondVesselAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var pilot = new BotClient("Pilot", "pilot-" + Guid.NewGuid().ToString("N"));
        await using var walker = new BotClient("Walker", "walker-" + Guid.NewGuid().ToString("N"));
        var vessels = await LaunchAsync(server.Port, token, (pilot, 1001), (walker, 2001));
        Guid station = vessels[0], ship = vessels[1];
        pilot.CompleteDock(Guid.Empty, Guid.Empty, station, 1001, ship, 2001, "");
        pilot.UploadVessel(station, Vessel(station, 1001, 2001));
        await walker.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == station && s.Text.Contains("uid = 2001"), token);

        string WithBill(string vessel) => vessel.Replace("uid = 2001\n", "uid = 2001\ncrew = Bill Kerman\n");
        walker.UploadVessel(ship, WithBill(Vessel(ship, 2001)));
        walker.UploadVessel(station, WithBill(Vessel(station, 1001, 2001)));
        await pilot.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == station && s.Text.Contains("Bill Kerman"), token);
        Assert.IsFalse(pilot.Unread.OfType<VesselProtoSnapshot>().Any(s => s.VesselId == ship), "the ship is back beside the station");

        await using var late = new BotClient("Late", "late-" + Guid.NewGuid().ToString("N"));
        await late.ConnectAsync(server.Port, token);
        late.RequestVessels();
        StringAssert.Contains((await late.WaitForAsync<VesselProtoSnapshot>(_ => true, token)).Text, "Bill Kerman");
        await Task.Delay(500, token);
        Assert.IsFalse(late.Unread.OfType<VesselProtoSnapshot>().Any(s => s.VesselId == ship));
    }

    /// <summary>
    /// The kerbal climbs into the part that the pilot drops, and that news is faster than the new vessel. The pilot hears of it, and the
    /// vessel is still the pilot's.
    /// </summary>
    [TestMethod]
    public async Task AKerbalWhoBoardsAVesselThatJustSplitOffDoesNotBringItAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var pilot = new BotClient("Pilot", "pilot-" + Guid.NewGuid().ToString("N"));
        await using var walker = new BotClient("Walker", "walker-" + Guid.NewGuid().ToString("N"));
        var station = (await LaunchAsync(server.Port, token, (pilot, 1001), (walker, 2001)))[0];

        var cabin = Guid.NewGuid();
        pilot.AcquireControl(cabin);
        await walker.WaitForAsync<ControlSnapshot>(s => s.VesselId == cabin && s.Player == "Pilot", token);
        var withBill = Vessel(cabin, 1002).Replace("uid = 1002\n", "uid = 1002\ncrew = Bill Kerman\n");
        walker.UploadVessel(cabin, withBill);
        await pilot.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == cabin && s.Text.Contains("Bill Kerman"), token);
        Assert.IsFalse((await VesselsAsync(server.Port, token)).ContainsKey(cabin), "the vessel is stored as one of the walker");

        pilot.UploadVessel(cabin, withBill);
        await walker.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == cabin, token);
        var vessels = await VesselsAsync(server.Port, token);
        StringAssert.Contains(vessels[cabin], "Bill Kerman");
        Assert.IsTrue(vessels.ContainsKey(station));
    }

    /// <summary>
    /// A passenger can get the controls of the part that left before the pilot has sent it. The server keeps the version of the pilot,
    /// so that a later player gets the part, and nobody aboard is lost when the passenger's game crashes.
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ThePilotSendsTheVesselThatSplitOffAlsoWhenAPassengerFliesItAsync(bool passengerFirst)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var pilot = new BotClient("Pilot", "pilot-" + Guid.NewGuid().ToString("N"));
        await using var walker = new BotClient("Walker", "walker-" + Guid.NewGuid().ToString("N"));
        await pilot.ConnectAsync(server.Port, token);
        await walker.ConnectAsync(server.Port, token);
        Guid station = Guid.NewGuid(), cabin = Guid.NewGuid();
        pilot.UploadVessel(station, Vessel(station, 1001, 1002));
        await walker.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == station, token);
        pilot.AcquireControl(station);
        pilot.Undock(station, 1002, cabin);
        if (passengerFirst)
        {
            walker.AcquireControl(cabin);
            await pilot.WaitForAsync<ControlSnapshot>(s => s.VesselId == cabin && s.Player == "Walker", token);
        }

        pilot.UploadVessel(cabin, Vessel(cabin, 1002));
        pilot.UploadVessel(station, Vessel(station, 1001));
        await walker.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == cabin, token);
        await Task.Delay(500, token);
        CollectionAssert.AreEquivalent(new[] { station, cabin }, (await VesselsAsync(server.Port, token)).Keys);
    }

    /// <summary>What a player gets who joins now</summary>
    private async Task<Dictionary<Guid, string>> VesselsAsync(int port, CancellationToken token)
    {
        await using var late = new BotClient("Late", "late-" + Guid.NewGuid().ToString("N"));
        await late.ConnectAsync(port, token);
        late.RequestVessels();
        var first = await late.WaitForAsync<VesselProtoSnapshot>(_ => true, token);
        await Task.Delay(500, token);
        return late.Unread.OfType<VesselProtoSnapshot>().Prepend(first).GroupBy(s => s.VesselId).ToDictionary(g => g.Key, g => g.Last().Text);
    }

    private static string Vessel(Guid id, params uint[] parts) => AgencyVesselOwnershipTest.FixtureVessel(id, "Fixture", parts);

    /// <summary>One vessel for each bot, and everybody has seen all of them.</summary>
    private static async Task<Guid[]> LaunchAsync(int port, CancellationToken token, params (BotClient Bot, uint Part)[] launches)
    {
        foreach (var (bot, _) in launches) await bot.ConnectAsync(port, token);
        var ids = launches.Select(_ => Guid.NewGuid()).ToArray();
        for (var i = 0; i < launches.Length; i++)
        {
            launches[i].Bot.UploadVessel(ids[i], Vessel(ids[i], launches[i].Part));
            foreach (var other in launches.Where(l => l.Bot != launches[i].Bot))
                await other.Bot.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == ids[i], token);
        }
        return ids;
    }

    [TestMethod]
    public async Task TwoPlayersWhoDockToTheSameVesselAtTheSameTimeLoseNothingAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var pilot = new BotClient("Pilot", "pilot-" + Guid.NewGuid().ToString("N"));
        await using var first = new BotClient("First", "first-" + Guid.NewGuid().ToString("N"));
        await using var second = new BotClient("Second", "second-" + Guid.NewGuid().ToString("N"));
        var ids = await LaunchAsync(server.Port, token, (pilot, 1001), (first, 2001), (second, 3001));
        Guid station = ids[0], one = ids[1], two = ids[2];

        first.CompleteDock(Guid.Empty, Guid.Empty, station, 1001, one, 2001, "");
        first.UploadVessel(station, Vessel(station, 1001, 2001));
        await pilot.WaitForAsync<VesselRemoveSnapshot>(s => s.VesselId == one, token);
        // The second game had not heard of the first docking.
        second.CompleteDock(Guid.Empty, Guid.Empty, station, 1001, two, 3001, "");
        second.UploadVessel(station, Vessel(station, 1001, 3001));

        // It gets the right station and the own vessel, until the pilot's game has docked both.
        await second.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == station && s.Text.Contains("uid = 2001") && !s.Text.Contains("uid = 3001"), token);
        await second.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == two, token);
        pilot.UploadVessel(station, Vessel(station, 1001, 2001, 3001));
        await second.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == station && s.Text.Contains("uid = 2001") && s.Text.Contains("uid = 3001"), token);
        await second.WaitForAsync<VesselRemoveSnapshot>(s => s.VesselId == two, token);
    }

    [TestMethod]
    public async Task NobodyGetsADockedVesselBackBeforeTheMergedOneCameAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var host = new BotClient("Host", "host-" + Guid.NewGuid().ToString("N"));
        await using var guest = new BotClient("Guest", "guest-" + Guid.NewGuid().ToString("N"));
        var ids = await LaunchAsync(server.Port, token, (host, 1001), (guest, 2001));
        Guid station = ids[0], ship = ids[1];

        guest.CompleteDock(Guid.Empty, Guid.Empty, station, 1001, ship, 2001, "");
        await host.WaitForAsync<VesselCoupleSnapshot>(s => s.CoupledVesselId == ship, token);
        // Every game asks for the vessels that it lacks now and then, and the host may have sent the ship before it heard of the docking.
        host.UploadVessel(ship, Vessel(ship, 2001));
        guest.RequestVessels();
        await guest.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == station, token);
        guest.UploadVessel(station, Vessel(station, 1001, 2001));
        await guest.WaitForAsync<VesselRemoveSnapshot>(s => s.VesselId == ship, token);

        Assert.IsFalse(guest.Unread.OfType<VesselProtoSnapshot>().Any(s => s.VesselId == ship));
    }

    [TestMethod]
    public async Task ACopyWithoutTheDockedVesselOnlyCountsAfterAnUndockingAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var driver = new BotClient("Driver", "driver-" + Guid.NewGuid().ToString("N"));
        await using var walker = new BotClient("Walker", "walker-" + Guid.NewGuid().ToString("N"));
        var ids = await LaunchAsync(server.Port, token, (driver, 1001), (walker, 2001));
        Guid rover = ids[0], kerbal = ids[1];
        walker.CompleteDock(Guid.Empty, Guid.Empty, rover, 1001, kerbal, 2001, "");
        walker.UploadVessel(rover, Vessel(rover, 1001, 2001));
        await driver.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == rover, token);

        driver.UploadVessel(rover, Vessel(rover, 1001));
        await driver.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == rover && s.Text.Contains("uid = 2001"), token);
        Assert.IsFalse(walker.Unread.OfType<VesselProtoSnapshot>().Any(s => s.VesselId == rover), "The others must not get the old copy.");

        driver.Undock(rover, 2001, Guid.NewGuid());
        driver.UploadVessel(rover, Vessel(rover, 1001));
        await walker.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == rover && !s.Text.Contains("uid = 2001"), token);
    }
}
