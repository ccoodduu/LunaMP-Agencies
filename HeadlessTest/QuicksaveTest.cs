using HeadlessTest.Infrastructure;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Quicksave;
using LmpCommon.Message.Data.Warp;
using LmpCommon.Quicksave;
using LmpCommon.Time;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// Players save and go back together, with a real server that restarts. The rules of the vote are tested in LmpCommonTest.
/// </summary>
[TestClass]
[DoNotParallelize]
public class QuicksaveTest
{
    public TestContext TestContext { get; set; }

    [TestMethod]
    public async Task BothReturnToTheirPlacesWhileTheClockStandsStillAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var anna = Bot("Anna");
        await using var bob = Bot("Bob");
        foreach (var bot in new[] { anna, bob }) await JoinAsync(bot, server, token);

        anna.Quicksave(QuicksaveAction.Propose);
        Assert.AreEqual(GoBackState.Idle, (await NoticeAsync(anna, QuicksaveNotice.NoQuicksave, token)).State);

        // The vessel is only sent when the server asks for it, right before the place, and it must be in the save.
        var vessel = Guid.NewGuid();
        var place = new PlayerPlace { Scene = PlaceScene.Flight, VesselId = vessel, Kerbal = "Bill Kerman", Flies = true };
        var taken = await anna.UniversalTimeAsync(token) + 5; // no time that the server could have by itself
        anna.Quicksave(QuicksaveAction.Save);
        foreach (var bot in new[] { anna, bob })
        {
            var capture = (await bot.WaitForAsync<CaptureSnapshot>(_ => true, token)).Id;
            if (bot == anna) anna.UploadVessel(vessel, AgencyVesselOwnershipTest.FixtureVessel(vessel, "Lander", 1001));
            bot.SendPlace(capture, bot == anna ? taken : double.NaN, bot == anna ? place : new PlayerPlace { Scene = PlaceScene.TrackingStation });
        }

        foreach (var bot in new[] { anna, bob }) CollectionAssert.AreEqual(new[] { "Anna" }, (await NoticeAsync(bot, QuicksaveNotice.Saved, token)).NoticePlayers);
        anna.Quicksave(QuicksaveAction.Save);
        await NoticeAsync(anna, QuicksaveNotice.TooSoon, token);

        anna.RemoveVessel(vessel);
        anna.Quicksave(QuicksaveAction.Propose);
        var asked = await StateAsync(bob, GoBackState.Proposed, token);
        Assert.AreEqual(("Anna", "(quicksave by Anna)"), (asked.Proposer, asked.Point));
        CollectionAssert.AreEqual(new[] { "Bob" }, asked.Missing);
        bob.Quicksave(QuicksaveAction.Decline, asked.Id);
        CollectionAssert.AreEqual(new[] { "Bob" }, (await NoticeAsync(anna, QuicksaveNotice.Declined, token)).NoticePlayers);

        bob.Quicksave(QuicksaveAction.Propose);
        asked = (await anna.WaitForAsync<QuicksaveSnapshot>(s => s.Info.State == GoBackState.Proposed && s.Info.Proposer == "Bob", token)).Info;
        foreach (var bot in new[] { anna, bob }) bot.ArmExpectedDisconnect(reason => reason.StartsWith(GoBackInfo.Farewell, StringComparison.Ordinal));
        var lines = server.Lines;
        anna.Quicksave(QuicksaveAction.Accept, asked.Id);
        foreach (var bot in new[] { anna, bob })
        {
            await StateAsync(bot, GoBackState.GoingBack, token);
            await bot.WaitForDisconnectAsync(token);
        }

        await server.WaitForRestartAsync(lines, token);
        await anna.ConnectAsync(server.Port, token);
        await anna.UniversalTimeAsync(token); // asks for the subspaces, as every game does when it joins
        var held = await anna.WaitForAsync<SharedClockSnapshot>(_ => true, token);
        Assert.AreEqual((SharedClockState.Holding, 0.0), (held.State, held.Segment.Rate), "known before the first scene");
        CollectionAssert.AreEqual(new[] { "Anna", "Bob" }, held.Missing.ToArray());
        Assert.AreEqual(taken, held.Segment.Time, 0.001, "the time at which the vessels were taken");
        anna.RequestVessels();
        await anna.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == vessel, token);
        Assert.AreEqual(place.ToString(), (await ReadyAsync(anna, token)).ToString());

        await bob.ConnectAsync(server.Port, token);
        Assert.AreEqual(PlaceScene.TrackingStation, (await ReadyAsync(bob, token)).Scene);
        anna.SharedClock(SharedClockAction.Back);
        await bob.WaitForAsync<SharedClockSnapshot>(s => s.State == SharedClockState.Holding && s.Missing.SequenceEqual(new[] { "Bob" }), token);
        await Task.Delay(3000, token);
        Assert.AreEqual(held.Segment.Time, await anna.UniversalTimeAsync(token), 1, "seconds have passed, but not in the game");
        bob.SharedClock(SharedClockAction.Back);
        var runs = await anna.WaitForAsync<SharedClockSnapshot>(s => s.Notice == SharedClockNotice.Resumed, token);
        Assert.AreEqual((SharedClockState.Idle, 1.0, held.Segment.Time), (runs.State, runs.Segment.Rate, runs.Segment.Time));
        await Task.Delay(3000, token);
        Assert.IsTrue(await anna.UniversalTimeAsync(token) > held.Segment.Time + 2, "the clock runs again");
    }

    /// <summary>The first player is alone, and another one never comes back.</summary>
    [TestMethod]
    public async Task WhoIsAloneConfirmsAndNobodyWaitsForEverAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var anna = Bot("Anna");
        await using var bob = Bot("Bob");
        await JoinAsync(anna, server, token);
        anna.Quicksave(QuicksaveAction.Save); // no answer with a place, so the server saves without
        await NoticeAsync(anna, QuicksaveNotice.Saved, token);
        await GoBackAloneAsync(server, anna, token);
        await anna.ConnectAsync(server.Port, token);
        Assert.AreEqual(PlaceScene.SpaceCenter, (await ReadyAsync(anna, token)).Scene, "the save does not know where Anna was");
        anna.SharedClock(SharedClockAction.Back);
        await anna.WaitForAsync<SharedClockSnapshot>(s => s.Notice == SharedClockNotice.Resumed && s.State == SharedClockState.Idle, token);

        await JoinAsync(bob, server, token);
        await GoBackAsync(server, () => _ = server.TypeAsync("/goback 1", "", token), token, anna, bob);
        await anna.ConnectAsync(server.Port, token);
        await ReadyAsync(anna, token);
        anna.SharedClock(SharedClockAction.Back);
        await anna.WaitForAsync<SharedClockSnapshot>(s => s.State == SharedClockState.Holding && s.Missing.SequenceEqual(new[] { "Bob" }), token);
        anna.SharedClock(SharedClockAction.GoOn);
        var runs = await anna.WaitForAsync<SharedClockSnapshot>(s => s.Notice == SharedClockNotice.Resumed, token);
        Assert.AreEqual((SharedClockState.Idle, 1.0), (runs.State, runs.Segment.Rate));
    }

    [TestMethod]
    public async Task NobodyLosesWhatWasDoneWithoutBeingAskedAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var anna = Bot("Anna");
        await using var bob = Bot("Bob");
        await JoinAsync(anna, server, token);
        anna.Quicksave(QuicksaveAction.Save);
        await NoticeAsync(anna, QuicksaveNotice.Saved, token);

        var station = Guid.NewGuid();
        await JoinAsync(bob, server, token);
        bob.UploadVessel(station, AgencyVesselOwnershipTest.FixtureVessel(station, "Station", 1001));
        await anna.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == station, token);
        anna.Quicksave(QuicksaveAction.Propose);
        CollectionAssert.AreEqual(new[] { "Bob" }, (await StateAsync(anna, GoBackState.Proposed, token)).Missing);
        await bob.DisconnectForReconnectAsync(token);
        CollectionAssert.AreEqual(new[] { "Bob" }, (await NoticeAsync(anna, QuicksaveNotice.SomebodyAway, token)).NoticePlayers, "leaving is no consent");

        // The server still knows it after a restart.
        anna.ArmExpectedDisconnect(_ => true);
        await server.TypeAsync("/restartserver", "All systems up and running", token);
        await JoinAsync(anna, server, token);
        anna.Quicksave(QuicksaveAction.Propose);
        var refused = await NoticeAsync(anna, QuicksaveNotice.SomebodyAway, token);
        Assert.AreEqual(GoBackState.Idle, refused.State);
        CollectionAssert.AreEqual(new[] { "Bob" }, refused.NoticePlayers);

        // The host can, and after that Bob has nothing to lose any more.
        await GoBackAsync(server, () => _ = server.TypeAsync($"/goback {Path.GetFileName(Directory.GetFiles(Path.Combine(server.Root, "RestorePoints"), "*(quicksave by Anna).zip").Single())}", "", token), token, anna);
        await JoinAsync(anna, server, token);
        await GoBackAloneAsync(server, anna, token);
    }

    /// <summary>
    /// Anna's computer is busy, so her clock is late, and Bob answers later. In orbit that does not matter, but a burning rocket would
    /// only coast for the difference.
    /// </summary>
    [TestMethod]
    public async Task APointHasTheTimeOfTheRocketInTheAirAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var anna = Bot("Anna");
        await using var bob = Bot("Bob");
        foreach (var bot in new[] { anna, bob }) await JoinAsync(bot, server, token);
        var late = await anna.UniversalTimeAsync(token) - 1.5;

        string Vessel(Guid id, string situation, double time) => AgencyVesselOwnershipTest.FixtureVessel(id, "Vessel", 1001).Replace("sit = ORBITING", $"sit = {situation}")
            .Replace("body = Kerbin", FormattableString.Invariant($"body = Kerbin\nEPH = {time}"));
        async Task FlyAsync(BotClient bot, string situation, double time)
        {
            var id = Guid.NewGuid();
            bot.UploadVessel(id, Vessel(id, situation, time));
            var other = bot == anna ? bob : anna;
            await other.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == id, token);
            bot.AcquireControl(id);
            await other.WaitForAsync<ControlSnapshot>(s => s.VesselId == id && s.Player == bot.Name, token);
        }

        await FlyAsync(anna, "FLYING", late);
        await FlyAsync(bob, "ORBITING", late - 1);
        anna.Quicksave(QuicksaveAction.Save);
        foreach (var bot in new[] { anna, bob })
            bot.SendPlace((await bot.WaitForAsync<CaptureSnapshot>(_ => true, token)).Id, bot == anna ? late : late + 2, new PlayerPlace());
        await NoticeAsync(anna, QuicksaveNotice.Saved, token);
        await server.TypeAsync("/savepoint by the host", "saved", token);

        var times = Directory.GetFiles(Path.Combine(server.Root, "RestorePoints"), "*.zip").Select(zip =>
        {
            using var archive = ZipFile.OpenRead(zip);
            using var reader = new StreamReader(archive.GetEntry("Universe/RestorePoint.txt")!.Open());
            return double.Parse(reader.ReadToEnd().Split('\n').Single(l => l.StartsWith("UniversalTime")).Split('=')[1], CultureInfo.InvariantCulture);
        }).ToArray();
        CollectionAssert.AreEqual(new[] { late, late }, times);
    }

    /// <summary>Bob's game takes long to load, and Anna crashes again meanwhile.</summary>
    [DataTestMethod]
    [DataRow(false, DisplayName = "with F9")]
    [DataRow(true, DisplayName = "with /goback")]
    public async Task WhoIsStillOnTheWayComesBackAlsoTheSecondTimeAsync(bool byHost)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var anna = Bot("Anna");
        await using var bob = Bot("Bob");
        foreach (var bot in new[] { anna, bob }) await JoinAsync(bot, server, token);
        anna.Quicksave(QuicksaveAction.Save);
        foreach (var bot in new[] { anna, bob })
            bot.SendPlace((await bot.WaitForAsync<CaptureSnapshot>(_ => true, token)).Id, double.NaN, new PlayerPlace { Scene = PlaceScene.TrackingStation });
        await NoticeAsync(anna, QuicksaveNotice.Saved, token);

        await GoBackAsync(server, () => _ = server.TypeAsync("/goback 1", "", token), token, anna, bob);
        await anna.ConnectAsync(server.Port, token);
        await ReadyAsync(anna, token);
        anna.SharedClock(SharedClockAction.Back);
        if (byHost) await GoBackAsync(server, () => _ = server.TypeAsync("/goback 2", "", token), token, anna); // 1 is the state before the first time
        else await GoBackAloneAsync(server, anna, token);

        await anna.ConnectAsync(server.Port, token);
        await anna.UniversalTimeAsync(token);
        var held = await anna.WaitForAsync<SharedClockSnapshot>(_ => true, token);
        Assert.AreEqual(SharedClockState.Holding, held.State);
        CollectionAssert.AreEqual(new[] { "Anna", "Bob" }, held.Missing.ToArray());
        await bob.ConnectAsync(server.Port, token);
        Assert.AreEqual(PlaceScene.TrackingStation, (await ReadyAsync(bob, token)).Scene);
    }

    /// <summary>A disk that is full, or a program that blocks the file.</summary>
    [TestMethod]
    public async Task PlayersHearWhenTheServerCannotGoBackAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var anna = Bot("Anna");
        await JoinAsync(anna, server, token);
        anna.Quicksave(QuicksaveAction.Save);
        await NoticeAsync(anna, QuicksaveNotice.Saved, token);

        var order = Directory.CreateDirectory(Path.Combine(server.Root, "RestorePoints", "GoBackTo.txt"));
        anna.Quicksave(QuicksaveAction.Propose);
        anna.Quicksave(QuicksaveAction.Accept, (await StateAsync(anna, GoBackState.Proposed, token)).Id);
        Assert.AreEqual(GoBackState.Idle, (await NoticeAsync(anna, QuicksaveNotice.NotPossible, token)).State);

        order.Delete();
        await GoBackAloneAsync(server, anna, token);
    }

    private static BotClient Bot(string name) => new(name, name.ToLowerInvariant() + "-" + Guid.NewGuid().ToString("N"));

    private static async Task JoinAsync(BotClient bot, ServerProcess server, CancellationToken token)
    {
        await bot.ConnectAsync(server.Port, token);
        bot.SharedClock(SharedClockAction.Ready);
        bot.Quicksave(QuicksaveAction.Ready);
        await StateAsync(bot, GoBackState.Idle, token);
    }

    private static async Task<PlayerPlace> ReadyAsync(BotClient bot, CancellationToken token)
    {
        bot.SharedClock(SharedClockAction.Ready);
        bot.Quicksave(QuicksaveAction.Ready);
        return (await bot.WaitForAsync<PlaceSnapshot>(_ => true, token)).Place;
    }

    /// <summary>Nobody else has to agree, but the player reads what will be lost.</summary>
    private static async Task GoBackAloneAsync(ServerProcess server, BotClient bot, CancellationToken token)
    {
        bot.Quicksave(QuicksaveAction.Propose);
        var asked = await StateAsync(bot, GoBackState.Proposed, token);
        CollectionAssert.AreEqual(new[] { bot.Name }, asked.Missing);
        await GoBackAsync(server, () => bot.Quicksave(QuicksaveAction.Accept, asked.Id), token, bot);
    }

    private static async Task GoBackAsync(ServerProcess server, Action ask, CancellationToken token, params BotClient[] players)
    {
        foreach (var bot in players) bot.ArmExpectedDisconnect(reason => reason.StartsWith(GoBackInfo.Farewell, StringComparison.Ordinal));
        var lines = server.Lines;
        ask();
        foreach (var bot in players) await bot.WaitForDisconnectAsync(token);
        await server.WaitForRestartAsync(lines, token);
    }

    private static async Task<GoBackInfo> NoticeAsync(BotClient bot, QuicksaveNotice notice, CancellationToken token) =>
        (await bot.WaitForAsync<QuicksaveSnapshot>(s => s.Info.Notice == notice, token)).Info;

    private static async Task<GoBackInfo> StateAsync(BotClient bot, GoBackState state, CancellationToken token) =>
        (await bot.WaitForAsync<QuicksaveSnapshot>(s => s.Info.State == state, token)).Info;
}
