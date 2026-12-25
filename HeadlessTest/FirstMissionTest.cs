using HeadlessTest.Infrastructure;
using LmpCommon.Missions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// The server ticks off the first missions from what the games send anyway, for the whole agency, and keeps the ticks.
/// </summary>
[TestClass]
[DoNotParallelize]
public class FirstMissionTest
{
    public TestContext TestContext { get; set; }

    private static string Vessel(Guid id, string type, string body, params (uint Part, uint Launch, string[] Crew)[] parts)
    {
        var text = AgencyVesselOwnershipTest.FixtureVessel(id, "Swift", parts.Select(p => p.Part).ToArray()).Replace("type = Ship", "type = " + type);
        foreach (var part in parts)
            text = text.Replace($"uid = {part.Part}\n", $"uid = {part.Part}\nmid = {part.Launch}\n" + string.Concat(part.Crew.Select(c => $"crew = {c}\n")));
        return text.Replace("body = Kerbin", "body = " + body);
    }

    [TestMethod]
    public async Task AFlightOfTwoTicksOffTheStepsAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.AgencyForNewPlayers = "Together");
        await using var ann = Bot("Ann");
        await using var bob = Bot("Bob");
        await ann.ConnectAsync(server.Port, token);
        await bob.ConnectAsync(server.Port, token);
        foreach (var bot in new[] { ann, bob })
        {
            bot.RequestLogbook();
            Assert.AreEqual("", (await bot.WaitForAsync<MissionsSnapshot>(_ => true, token)).Ticks);
        }

        var ship = Guid.NewGuid();
        ann.UploadVessel(ship, Vessel(ship, "Ship", "Kerbin", (1001, 7, new[] { "Jebediah Kerman", "Bill Kerman" })));
        await bob.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == ship, token);
        ann.AcquireControl(ship);
        ann.AcquireAvatar("Jebediah Kerman");
        bob.AcquireAvatar("Bill Kerman");
        await ann.WaitForAsync<AvatarSnapshot>(s => s.Player == "Bob", token);
        await bob.WaitForAsync<ControlSnapshot>(s => s.Granted && s.Player == "Ann", token);

        // Who is aboard is reported again and again, as the games do, and the height comes before the situation.
        async Task FliesAsync(string situation, double height, string ticks)
        {
            var seen = bob.WaitForAsync<MissionsSnapshot>(s => s.Ticks == ticks, token);
            while (!seen.IsCompleted)
            {
                ann.SendAboard(ship, "Jebediah Kerman", 0);
                bob.SendAboard(ship, "Bill Kerman", 0);
                ann.SendPosition(ship, "Kerbin", height, 100);
                ann.SendSituation(ship, "Swift", situation, "Kerbin");
                await Task.WhenAny(seen, Task.Delay(100, token));
            }

            await seen;
        }

        ann.SendAboard(ship, "Jebediah Kerman", 0);
        bob.SendAboard(ship, "Bill Kerman", 0);
        ann.SendSituation(ship, "Swift", "PRELAUNCH", "Kerbin");
        await FliesAsync("FLYING", 200, "Hop.1 Ann+Bob");
        await FliesAsync("SUB_ORBITAL", 71000, "Hop.1 Ann+Bob, Hop.2 Ann+Bob, Space.1 Ann+Bob, Space.2 Ann+Bob");

        // The kerbals who are away are in the file too, and the player recovers before the news of the landing.
        ann.TickMission(MissionId.Walk, 0, true);
        await bob.WaitForAsync<MissionsSnapshot>(s => s.Ticks.StartsWith("Walk.1 Ann, Hop.1"), token);
        foreach (var bot in new[] { ann, bob }) bot.ArmExpectedDisconnect(reason => reason.Contains("shutting down", StringComparison.Ordinal));
        await server.StopWithSignalAsync("TERM", token);
        await server.StartAgainAsync(token);
        await ann.ConnectAsync(server.Port, token);
        ann.RequestLogbook();
        Assert.IsTrue((await ann.WaitForAsync<MissionsSnapshot>(_ => true, token)).Ticks.EndsWith("Space.2 Ann+Bob"));
        ann.RemoveVessel(ship);
        await ann.WaitForAsync<MissionsSnapshot>(s => s.Ticks == "Walk.1 Ann, Hop.1 Ann+Bob, Hop.2 Ann+Bob, Hop.3 Ann, Space.1 Ann+Bob, Space.2 Ann+Bob, Space.3 Ann", token);
        ann.TickMission(MissionId.Walk, 0, false);
        await ann.WaitForAsync<MissionsSnapshot>(s => s.Ticks.StartsWith("Hop.1"), token);
    }

    [TestMethod]
    public async Task DockingAndAFlagOnTheMunAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.AgencyForNewPlayers = "Together");
        await using var ann = Bot("Ann");
        await using var bob = Bot("Bob");
        await ann.ConnectAsync(server.Port, token);
        await bob.ConnectAsync(server.Port, token);
        Guid station = Guid.NewGuid(), ship = Guid.NewGuid(), flag = Guid.NewGuid(), kerbal = Guid.NewGuid();
        var merged = Vessel(station, "Station", "Kerbin", (2001, 7, new[] { "Jebediah Kerman", "Bill Kerman" }), (1001, 8, Array.Empty<string>()));
        ann.UploadVessel(station, Vessel(station, "Station", "Kerbin", (2001, 7, new[] { "Jebediah Kerman" })));
        bob.UploadVessel(ship, Vessel(ship, "Ship", "Kerbin", (1001, 8, new[] { "Bill Kerman" })));
        await ann.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == ship, token);
        await bob.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == station, token);
        ann.AcquireControl(station);
        bob.AcquireControl(ship);
        await ann.WaitForAsync<ControlSnapshot>(s => s.Player == "Bob" && s.Granted, token);
        await bob.WaitForAsync<ControlSnapshot>(s => s.Player == "Ann" && s.Granted, token);

        ann.SendPosition(station, "Kerbin", 100000, 2200);
        ann.SendSituation(station, "Nest", "ORBITING", "Kerbin", "Station");
        bob.SendPosition(ship, "Kerbin", 100000, 2200);
        bob.SendSituation(ship, "Swift", "ORBITING", "Kerbin");
        await ann.WaitForAsync<MissionsSnapshot>(s => s.Ticks.Contains("Docking.1 Ann+Bob") && s.Ticks.Contains("Station.1 Ann"), token);

        bob.CompleteDock(Guid.Empty, Guid.Empty, station, 2001, ship, 1001, "");
        await ann.WaitForAsync<MissionsSnapshot>(s => s.Ticks.Contains("Docking.2 Ann+Bob") && s.Ticks.Contains("Station.2 Ann+Bob"), token);
        // Bill climbed from the part of his ship into the station.
        ann.UploadVessel(station, merged);
        await bob.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == station && s.Text.Contains("Bill"), token);
        await RepeatAsync(ann, s => s.Ticks.Contains("Docking.3"), token, () => ann.SendSituation(station, "Nest", "ORBITING", "Kerbin", "Station"));

        bob.UploadVessel(kerbal, Vessel(kerbal, "EVA", "Mun", (4001, 8, new[] { "Bob Kerman" })));
        bob.AcquireControl(kerbal);
        await ann.WaitForAsync<ControlSnapshot>(s => s.VesselId == kerbal && s.Granted, token);
        bob.SendSituation(kerbal, "Bob Kerman", "LANDED", "Mun", "EVA");
        await ann.WaitForAsync<MissionsSnapshot>(s => s.Ticks.EndsWith("MunLanding.2 Bob"), token);
        bob.UploadVessel(flag, Vessel(flag, "Flag", "Mun", (3001, 0, Array.Empty<string>())));
        var ticks = (await ann.WaitForAsync<MissionsSnapshot>(s => s.Ticks.Contains("MunLanding.3"), token)).Ticks;
        Assert.IsTrue(ticks.EndsWith("MunLanding.2 Bob, MunLanding.3 Bob"), ticks);
    }

    /// <summary>
    /// A game also reports the craft near its own that nobody controls. That is no flight of its player. And who died is not at home, even when KSP brings the
    /// kerbal back.
    /// </summary>
    [TestMethod]
    public async Task OnlyWhoFliesDoesTheStepsAndTheDeadDoNoneAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.AgencyForNewPlayers = "Together");
        await using var ann = Bot("Ann");
        await using var bob = Bot("Bob");
        await ann.ConnectAsync(server.Port, token);
        await bob.ConnectAsync(server.Port, token);
        Guid ship = Guid.NewGuid(), walker = Guid.NewGuid();
        ann.UploadVessel(ship, Vessel(ship, "Ship", "Kerbin", (1001, 7, new[] { "Jebediah Kerman" })));
        await bob.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == ship, token);
        for (var i = 0; i < 3; i++)
        {
            bob.SendPosition(ship, "Kerbin", 100000, 2200);
            bob.SendSituation(ship, "Swift", "ORBITING", "Kerbin");
            await Task.Delay(300, token);
        }

        ann.RequestLogbook();
        Assert.AreEqual("", (await ann.WaitForAsync<MissionsSnapshot>(_ => true, token)).Ticks);

        ann.AcquireControl(ship);
        await bob.WaitForAsync<ControlSnapshot>(s => s.Granted && s.Player == "Ann", token);
        ann.SendPosition(ship, "Kerbin", 6000, 200);
        ann.SendSituation(ship, "Swift", "FLYING", "Kerbin");
        await bob.WaitForAsync<MissionsSnapshot>(s => s.Ticks == "Hop.2 Ann", token);
        ann.RemoveVessel(ship, reason: "Destroyed");
        await bob.WaitForAsync<VesselRemoveSnapshot>(s => s.VesselId == ship, token);
        ann.UploadVessel(walker, Vessel(walker, "EVA", "Kerbin", (4001, 8, new[] { "Jebediah Kerman" })));
        ann.AcquireControl(walker);
        await bob.WaitForAsync<ControlSnapshot>(s => s.VesselId == walker && s.Granted, token);
        for (var i = 0; i < 3; i++)
        {
            ann.SendSituation(walker, "Jebediah Kerman", "LANDED", "Kerbin", "EVA");
            await Task.Delay(300, token);
        }

        bob.RequestLogbook();
        Assert.AreEqual("Hop.2 Ann", (await bob.WaitForAsync<MissionsSnapshot>(_ => true, token)).Ticks);
    }

    private static async Task RepeatAsync(BotClient by, Func<MissionsSnapshot, bool> what, CancellationToken token, Action send)
    {
        var seen = by.WaitForAsync(what, token);
        while (!seen.IsCompleted)
        {
            send();
            await Task.WhenAny(seen, Task.Delay(500, token));
        }

        await seen;
    }

    private static BotClient Bot(string name) => new(name, name + "-" + Guid.NewGuid().ToString("N"));
}
