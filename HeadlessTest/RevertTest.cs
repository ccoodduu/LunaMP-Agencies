using HeadlessTest.Infrastructure;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Quicksave;
using LmpCommon.Message.Data.Warp;
using LmpCommon.Quicksave;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Settings.Definition;
using System;
using System.IO;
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
        anna.SendFunds(funds - 5000);
        anna.SendKerbal("Jeb Kerman", Kerbal("Assigned"));
        anna.UploadVessel(vessel, AgencyVesselOwnershipTest.FixtureVessel(vessel, "Kerbal X", 1001));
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
        Assert.AreEqual((1, 0), (Points(server, "before reverting").Length, Points(server, "before going back").Length));

        // Anna's game launches the same again and tells nobody, so the point is still the right one.
        foreach (var bot in new[] { anna, bob }) bot.SharedClock(SharedClockAction.Back);
        anna.Quicksave(QuicksaveAction.Revert, Launch);
        asked = await StateAsync(bob, GoBackState.Proposed, token);
        bob.Quicksave(QuicksaveAction.Decline, asked.Id);
        await NoticeAsync(anna, QuicksaveNotice.Declined, token);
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

    private static string Kerbal(string state) => $"name = Jeb Kerman\ntype = Crew\ntrait = Pilot\nstate = {state}\n";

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
