using HeadlessTest.Infrastructure;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Quicksave;
using LmpCommon.Message.Data.Warp;
using LmpCommon.Quicksave;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Settings.Definition;
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// A player reverts a launch and everybody goes back to the moment before it. What the game itself does after that, a launch or the
/// editor, is tested in the game.
/// </summary>
[TestClass]
[DoNotParallelize]
public class RevertTest
{
    private const int Launch = 1234567;

    public TestContext TestContext { get; set; }

    [TestMethod]
    public async Task ALaunchNeverHappenedWhenAllAgreeAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, preset: "sharedbase");
        await using var anna = Bot("Anna");
        await using var bob = Bot("Bob");
        var agency = await JoinAsync(anna, server, token);
        await JoinAsync(bob, server, token);
        var funds = agency.Agencies.Single(a => a.Id == agency.MyAgencyId).Funds;
        anna.SendKerbal("Jeb Kerman", Kerbal("Available"));
        await bob.WaitForAsync<KerbalProtoSnapshot>(s => s.Kerbal.Name == "Jeb Kerman", token);
        bob.Quicksave(QuicksaveAction.Save);
        foreach (var bot in new[] { anna, bob }) await AnswerAsync(bot, token);
        await NoticeAsync(bob, QuicksaveNotice.Saved, token);

        var vessel = Guid.NewGuid();
        var place = new PlayerPlace { Scene = PlaceScene.Flight, VesselId = Guid.NewGuid(), Kerbal = "Bill Kerman", Flies = true };
        anna.Quicksave(QuicksaveAction.Launch, Launch, "Kerbal X");
        await AnswerAsync(bob, token, place);
        while (Points(server, "launch of Kerbal X by Anna").Length == 0) await Task.Delay(20, token);
        var before = await anna.UniversalTimeAsync(token);
        anna.SendKerbal("Jeb Kerman", Kerbal("Assigned"));
        anna.UploadVessel(vessel, AgencyVesselOwnershipTest.FixtureVessel(vessel, "Kerbal X", 1001));
        anna.SendFunds(-5000, "VesselRollout");
        await bob.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == vessel, token);
        await bob.WaitForAsync<KerbalProtoSnapshot>(s => s.Kerbal.ConfigNodeText.Contains("Assigned"), token);

        anna.Quicksave(QuicksaveAction.Revert, Launch + 1);
        Assert.AreEqual(GoBackState.Idle, (await NoticeAsync(anna, QuicksaveNotice.NoLaunch, token)).State, "the server has no save of that launch");
        anna.Quicksave(QuicksaveAction.Revert, Launch);
        var asked = await StateAsync(bob, GoBackState.Proposed, token);
        Assert.AreEqual(("Anna", "(launch of Kerbal X by Anna)", Launch), (asked.Proposer, asked.Point, asked.Launch));
        CollectionAssert.AreEqual(new[] { "Bob" }, asked.Missing);
        bob.Quicksave(QuicksaveAction.Propose);
        CollectionAssert.AreEqual(new[] { "Bob" }, (await NoticeAsync(bob, QuicksaveNotice.OtherQuestion, token)).Missing, "F9 is no answer to another question");

        foreach (var bot in new[] { anna, bob }) bot.ArmExpectedDisconnect(reason => reason.StartsWith(GoBackInfo.Farewell, StringComparison.Ordinal));
        var lines = server.Lines;
        bob.Quicksave(QuicksaveAction.Accept, asked.Id);
        var going = await StateAsync(anna, GoBackState.GoingBack, token);
        Assert.AreEqual(("Anna", Launch), (going.Proposer, going.Launch), "Anna's game must know what to do when it is back");
        foreach (var bot in new[] { anna, bob }) await bot.WaitForDisconnectAsync(token);
        await server.WaitForRestartAsync(lines, token);

        agency = await anna.ConnectAsync(server.Port, token);
        Assert.AreEqual(funds, agency.Agencies.Single(a => a.Id == agency.MyAgencyId).Funds);
        Assert.AreEqual(before, await anna.UniversalTimeAsync(token), 1, "the time of the launch, although seconds have passed");
        anna.RequestKerbals();
        var roster = await anna.WaitForAsync<KerbalRosterSnapshot>(_ => true, token);
        StringAssert.Contains(roster.Kerbals.Single(k => k.Name == "Jeb Kerman").ConfigNodeText, "Available");
        Assert.IsFalse(File.Exists(Path.Combine(server.Root, "Universe", "Vessels", vessel + ".txt")));
        Assert.AreEqual(PlaceScene.SpaceCenter, (await ReadyAsync(anna, token)).Scene);
        await bob.ConnectAsync(server.Port, token);
        Assert.AreEqual(place.ToString(), (await ReadyAsync(bob, token)).ToString());
        CollectionAssert.AreEqual(new[] { place.VesselId }, (await StateAsync(anna, GoBackState.Idle, token)).Awaited, "a launch must not recover Bob's craft");
        Assert.AreEqual((1, 0), (Points(server, "before reverting").Length, Points(server, "before going back").Length));
        var launched = Points(server, "before reverting").Single();
        Assert.IsTrue(IsIn(launched, "Jeb Kerman", "state = Assigned") && IsIn(launched, "Funding", $"funds = {funds - 5000}") && IsIn(launched, vessel.ToString(), "name = Kerbal X"),
            "the launch had happened for the server, too");

        // Anna's game launches the same again, and the old point is still the right one.
        foreach (var bot in new[] { anna, bob }) bot.SharedClock(SharedClockAction.Back);
        var point = Points(server, "launch of").Single();
        anna.Quicksave(QuicksaveAction.Launch, Launch, "Kerbal X");
        await Task.Delay(1500, token);
        Assert.AreEqual(point, Points(server, "launch of").Single());
        anna.Quicksave(QuicksaveAction.Revert, Launch);
        asked = await StateAsync(bob, GoBackState.Proposed, token);
        bob.Quicksave(QuicksaveAction.Decline, asked.Id);
        await NoticeAsync(anna, QuicksaveNotice.Declined, token);
    }

    /// <summary>The crew, the vessel and the price come one after the other. No save may have only some of them.</summary>
    [TestMethod]
    public async Task ASaveHasAllOfALaunchOrNothingAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, preset: "sharedbase");
        await using var anna = Bot("Anna");
        await using var bob = Bot("Bob");
        var agency = await JoinAsync(anna, server, token);
        await JoinAsync(bob, server, token);
        var funds = agency.Agencies.Single(a => a.Id == agency.MyAgencyId).Funds;
        async Task<string> PointAsync(string reason)
        {
            while (Points(server, reason).Length == 0) await Task.Delay(20, token);
            return Points(server, reason).Single();
        }

        // Both at once
        anna.Quicksave(QuicksaveAction.Launch, 1, "First");
        bob.Quicksave(QuicksaveAction.Launch, 2, "Second");
        foreach (var reason in new[] { "launch of First by Anna", "launch of Second by Bob" })
            Assert.IsFalse(IsIn(await PointAsync(reason), "Funding", $"funds = {funds - 5000}"));

        // Bob launches between two pieces of Anna's launch.
        var vessel = Guid.NewGuid();
        anna.SendKerbal("Jeb Kerman", Kerbal("Assigned"));
        await bob.WaitForAsync<KerbalProtoSnapshot>(s => s.Kerbal.ConfigNodeText.Contains("Assigned"), token);
        bob.Quicksave(QuicksaveAction.Launch, 3, "Third");
        await Task.Delay(2000, token);
        Assert.AreEqual(0, Points(server, "launch of Third").Length, "Jeb is gone, and there is no vessel");
        anna.UploadVessel(vessel, AgencyVesselOwnershipTest.FixtureVessel(vessel, "Kerbal X", 1001));
        await bob.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == vessel, token);
        anna.SendFunds(-5000, "VesselRollout");
        var third = await PointAsync("launch of Third by Bob");
        Assert.IsTrue(IsIn(third, "Jeb Kerman", "state = Assigned") && IsIn(third, "Funding", $"funds = {funds - 5000}") && IsIn(third, vessel.ToString(), "name = Kerbal X"));

        // A quicksave waits in the same way.
        anna.Quicksave(QuicksaveAction.Launch, 4, "Fourth");
        await PointAsync("launch of Fourth by Anna");
        anna.SendKerbal("Bob Kerman", Kerbal("Assigned", "Bob Kerman"));
        await bob.WaitForAsync<KerbalProtoSnapshot>(s => s.Kerbal.Name == "Bob Kerman", token);
        bob.Quicksave(QuicksaveAction.Save);
        vessel = Guid.NewGuid();
        await Task.Delay(1000, token);
        anna.UploadVessel(vessel, AgencyVesselOwnershipTest.FixtureVessel(vessel, "Kerbal Y", 2001));
        anna.SendFunds(-1000, "VesselRollout");
        var quicksave = await PointAsync("quicksave by Bob");
        Assert.IsTrue(IsIn(quicksave, "Bob Kerman", "state = Assigned") && IsIn(quicksave, "Funding", $"funds = {funds - 6000}") && IsIn(quicksave, vessel.ToString(), "name = Kerbal Y"));

        // Bob's game is faster than the server, which waits one second for Anna.
        await NoticeAsync(bob, QuicksaveNotice.Saved, token);
        bob.Quicksave(QuicksaveAction.Launch, 5, "Fifth");
        bob.SendKerbal("Jeb Kerman", Kerbal("Available"));
        await Task.Delay(3000, token);
        Assert.AreEqual(0, Points(server, "launch of Fifth").Length, "a save with a piece of the launch is no use");
        bob.Quicksave(QuicksaveAction.Revert, 5);
        await NoticeAsync(bob, QuicksaveNotice.NoLaunch, token);
    }

    /// <summary>The server hears of every launch, also when the game refuses it a moment later, for example because of a locked part.</summary>
    [TestMethod]
    public async Task NobodyWaitsForALaunchThatTheGameRefusedAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, preset: "sharedbase");
        await using var anna = Bot("Anna");
        await using var bob = Bot("Bob");
        await JoinAsync(anna, server, token);
        await JoinAsync(bob, server, token);
        var walker = Guid.NewGuid();
        anna.UploadVessel(walker, AgencyVesselOwnershipTest.FixtureVessel(walker, "Jeb Kerman", 1001));
        await bob.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == walker, token);

        anna.Quicksave(QuicksaveAction.Launch, 1, "Refused");
        while (Points(server, "launch of Refused").Length == 0) await Task.Delay(20, token);
        anna.AcquireControl(walker);
        await bob.WaitForAsync<ControlSnapshot>(s => s.VesselId == walker && s.Player == "Anna", token);
        anna.SendKerbal("Jeb Kerman", Kerbal("Assigned"));
        await bob.WaitForAsync<KerbalProtoSnapshot>(s => s.Kerbal.ConfigNodeText.Contains("Assigned"), token);

        var asked = Stopwatch.StartNew();
        bob.Quicksave(QuicksaveAction.Save);
        while (Points(server, "quicksave by Bob").Length == 0) await Task.Delay(20, token);
        Assert.IsTrue(asked.Elapsed < TimeSpan.FromSeconds(9), $"the quicksave took {asked.Elapsed.TotalSeconds:0} s"); // 3 for the places, and 20 for a launch
    }

    /// <summary>
    /// Bob, whose game is too slow to tell where he is, launched before Anna and once more after her. She reverts, so he sits in his
    /// first flight again and can revert that one.
    /// </summary>
    [TestMethod]
    public async Task AnOlderLaunchCanBeRevertedAfterThatOfAnotherAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, preset: "sharedbase");
        await using var anna = Bot("Anna");
        await using var bob = Bot("Bob");
        foreach (var bot in new[] { anna, bob }) await JoinAsync(bot, server, token);
        async Task LaunchAsync(BotClient bot, int number, string craft, int minutesAgo)
        {
            bot.Quicksave(QuicksaveAction.Launch, number, craft);
            while (Points(server, "launch of " + craft).Length == 0) await Task.Delay(20, token);
            // The time of a point is that in its name.
            File.Move(Points(server, "launch of " + craft).Single(), Path.Combine(server.Root, "RestorePoints", $"{DateTime.Now.AddMinutes(-minutesAgo):yyyy-MM-dd HH-mm-ss} (launch of {craft} by {bot.Name}).zip"));
        }

        async Task<int> ProposeAsync(BotClient bot, int number, string point, int minutesAgo)
        {
            bot.Quicksave(QuicksaveAction.Revert, number);
            var state = (await bot.WaitForAsync<QuicksaveSnapshot>(s => s.Info.State == GoBackState.Proposed && s.Info.Proposer == bot.Name, token)).Info;
            Assert.AreEqual((point, number), (state.Point, state.Launch));
            Assert.AreEqual(minutesAgo, state.SecondsAgo / 60, 1);
            return state.Id;
        }

        await LaunchAsync(bob, 10, "One", 50);
        var vessel = Guid.NewGuid();
        bob.UploadVessel(vessel, AgencyVesselOwnershipTest.FixtureVessel(vessel, "One", 1001));
        await anna.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == vessel, token);
        bob.AcquireControl(vessel, true);
        await anna.WaitForAsync<ControlSnapshot>(s => s.VesselId == vessel && s.Player == "Bob" && s.Granted, token);
        await LaunchAsync(anna, 20, "Two", 30);
        await LaunchAsync(bob, 11, "Three", 10);

        var question = await ProposeAsync(anna, 20, "(launch of Two by Anna)", 30);
        foreach (var bot in new[] { anna, bob }) bot.ArmExpectedDisconnect(reason => reason.StartsWith(GoBackInfo.Farewell, StringComparison.Ordinal));
        var lines = server.Lines;
        bob.Quicksave(QuicksaveAction.Accept, question);
        foreach (var bot in new[] { anna, bob }) await bot.WaitForDisconnectAsync(token);
        await server.WaitForRestartAsync(lines, token);
        foreach (var bot in new[] { anna, bob }) await bot.ConnectAsync(server.Port, token);
        Assert.AreEqual(PlaceScene.SpaceCenter, (await ReadyAsync(anna, token)).Scene);
        var place = await ReadyAsync(bob, token);
        Assert.AreEqual((PlaceScene.Flight, vessel, true), (place.Scene, place.VesselId, place.Flies), "the server knows who flies what");
        foreach (var bot in new[] { anna, bob }) bot.SharedClock(SharedClockAction.Back);

        // The 30 minutes after Anna's launch never happened.
        bob.Quicksave(QuicksaveAction.Decline, await ProposeAsync(bob, 10, "(launch of One by Bob)", 20));
        await NoticeAsync(anna, QuicksaveNotice.Withdrawn, token);
        await ProposeAsync(anna, 20, "(launch of Two by Anna)", 0);
    }

    /// <summary>The host may do that while somebody is away, who can want the present back days later.</summary>
    [TestMethod]
    public async Task TheHostGoesBackToALaunchAsToAnyPointAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, preset: "sharedbase");
        await using var anna = Bot("Anna");
        await using var bob = Bot("Bob");
        foreach (var bot in new[] { anna, bob }) await JoinAsync(bot, server, token);
        anna.Quicksave(QuicksaveAction.Launch, Launch, "Kerbal X");
        while (Points(server, "launch of").Length == 0) await Task.Delay(20, token);
        await bob.DisconnectForReconnectAsync(token);
        await StateAsync(anna, GoBackState.Idle, token);
        await Task.Delay(500, token);
        anna.Quicksave(QuicksaveAction.Revert, Launch);
        CollectionAssert.AreEqual(new[] { "Bob" }, (await NoticeAsync(anna, QuicksaveNotice.SomebodyAway, token)).NoticePlayers);

        anna.ArmExpectedDisconnect(reason => reason.StartsWith(GoBackInfo.Farewell, StringComparison.Ordinal));
        await server.GoBackAsync(Path.GetFileNameWithoutExtension(Points(server, "launch of").Single()), token);
        Assert.AreEqual((0, 1), (Points(server, "before reverting").Length, Points(server, "before going back").Length));
    }

    [DataTestMethod]
    [DataRow(GameDifficulty.Normal, null, true)]
    [DataRow(GameDifficulty.Hard, null, true)]
    [DataRow(GameDifficulty.Normal, false, false)]
    public async Task TheSettingCountsOnEveryDifficultyAsync(GameDifficulty difficulty, bool? inFile, bool expected)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameDifficulty = difficulty, configure: server =>
        {
            if (inFile == null) return;
            var gameplay = new GameplaySettingsDefinition();
            gameplay.SetNormal();
            gameplay.CanRevert = inFile.Value;
            server.WriteSettings("GameplaySettings.xml", gameplay);
        });
        await using var anna = Bot("Anna");
        await JoinAsync(anna, server, token);
        anna.RequestSettings();
        var settings = await anna.WaitForAsync<SettingsSnapshot>(_ => true, token);
        Assert.AreEqual((expected, difficulty), (settings.CanRevert, settings.Difficulty));

        anna.Quicksave(QuicksaveAction.Launch, Launch, "Kerbal X");
        if (expected)
        {
            while (Points(server, "launch of").Length == 0) await Task.Delay(20, token);
        }
        else
        {
            await Task.Delay(2000, token);
            Assert.AreEqual(0, Points(server, "launch of").Length, "nobody can use it");
        }
    }

    private static string Kerbal(string state, string name = "Jeb Kerman") => $"name = {name}\ntype = Crew\ntrait = Pilot\nstate = {state}\n";

    /// <summary>Whether a file in the restore point with such a name has this text</summary>
    private static bool IsIn(string point, string file, string text)
    {
        using var zip = ZipFile.OpenRead(point);
        return zip.Entries.Where(e => e.FullName.Contains(file)).Any(e =>
        {
            using var reader = new StreamReader(e.Open());
            return reader.ReadToEnd().Contains(text);
        });
    }

    private static string[] Points(ServerProcess server, string reason) =>
        Directory.Exists(Path.Combine(server.Root, "RestorePoints")) ? Directory.GetFiles(Path.Combine(server.Root, "RestorePoints"), $"*({reason}*).zip") : Array.Empty<string>();

    private static BotClient Bot(string name) => new(name, name.ToLowerInvariant() + "-" + Guid.NewGuid().ToString("N"));

    private static async Task<AgencySyncSnapshot> JoinAsync(BotClient bot, ServerProcess server, CancellationToken token)
    {
        var agency = await bot.ConnectAsync(server.Port, token);
        bot.SharedClock(SharedClockAction.Ready);
        bot.Quicksave(QuicksaveAction.Ready);
        await StateAsync(bot, GoBackState.Idle, token);
        return agency;
    }

    private static async Task<PlayerPlace> ReadyAsync(BotClient bot, CancellationToken token)
    {
        bot.SharedClock(SharedClockAction.Ready);
        bot.Quicksave(QuicksaveAction.Ready);
        return (await bot.WaitForAsync<PlaceSnapshot>(_ => true, token)).Place;
    }

    private static async Task AnswerAsync(BotClient bot, CancellationToken token, PlayerPlace place = null) =>
        bot.SendPlace((await bot.WaitForAsync<CaptureSnapshot>(_ => true, token)).Id, double.NaN, place ?? new PlayerPlace());

    private static async Task<GoBackInfo> NoticeAsync(BotClient bot, QuicksaveNotice notice, CancellationToken token) =>
        (await bot.WaitForAsync<QuicksaveSnapshot>(s => s.Info.Notice == notice, token)).Info;

    private static async Task<GoBackInfo> StateAsync(BotClient bot, GoBackState state, CancellationToken token) =>
        (await bot.WaitForAsync<QuicksaveSnapshot>(s => s.Info.State == state, token)).Info;
}
