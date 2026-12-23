using HeadlessTest.Infrastructure;
using LmpCommon.Enums;
using LmpCommon.Logbook;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// Goals over the network: one list per agency, for everybody in it, also after a restart.
/// </summary>
[TestClass]
[DoNotParallelize]
public class GoalsTest
{
    public TestContext TestContext { get; set; }

    [TestMethod]
    public async Task MembersShareAListAndOthersNeverSeeItAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token);
        var bots = new[] { "Anna", "Bob", "Carl" }.Select(name => new BotClient(name, name + "-" + Guid.NewGuid().ToString("N"))).ToArray();
        var (anna, bob, carl) = (bots[0], bots[1], bots[2]);
        await using var _ = anna;
        await using var __ = bob;
        await using var ___ = carl;
        foreach (var bot in bots) await bot.ConnectAsync(server.Port, token);
        var agency = (await JoinAsync(bob, anna, server, token)).MyAgencyId;

        foreach (var bot in bots)
        {
            bot.RequestLogbook();
            Assert.AreEqual(0, (await bot.WaitForAsync<GoalsSnapshot>(_ => true, token)).Goals.Count);
        }

        Guid land = Guid.NewGuid(), dock = Guid.NewGuid();
        anna.ChangeGoal(GoalAction.Add, land, "Land on the Mun");
        await bob.WaitForAsync<GoalsSnapshot>(g => g.Goals.Any(x => x.Text == "Land on the Mun" && x.Player == "Anna"), token);
        bob.ChangeGoal(GoalAction.Edit, land, "Land on Minmus");
        bob.ChangeGoal(GoalAction.Tick, land);
        bob.ChangeGoal(GoalAction.Add, dock, "Dock");
        await anna.WaitForAsync<GoalsSnapshot>(g => g.Goals.Count == 2 && g.Goals[0].Text == "Land on Minmus" && g.Goals[0].DoneBy == "Bob", token);

        carl.ChangeGoal(GoalAction.Delete, land);
        carl.ChangeGoal(GoalAction.Add, Guid.NewGuid(), "Something of our own");
        Assert.AreEqual("Something of our own", (await carl.WaitForAsync<GoalsSnapshot>(g => g.Goals.Count > 0, token)).Goals.Single().Text);
        anna.ChangeGoal(GoalAction.Delete, dock);
        await bob.WaitForAsync<GoalsSnapshot>(g => g.Goals.Count == 1, token);
        Assert.IsFalse(anna.Unread.Concat(bob.Unread).OfType<GoalsSnapshot>().Any(g => g.Goals.Any(x => x.Player == "Carl")));

        foreach (var bot in bots) bot.ArmExpectedDisconnect(reason => reason.Contains("shutting down", StringComparison.Ordinal));
        await server.StopWithSignalAsync("TERM", token);
        await server.StartAgainAsync(token);
        Assert.AreEqual(agency, (await bob.ConnectAsync(server.Port, token)).MyAgencyId);
        bob.RequestLogbook();
        Assert.AreEqual("Land on Minmus", (await bob.WaitForAsync<GoalsSnapshot>(_ => true, token)).Goals.Single().Text);
    }

    [TestMethod]
    public async Task GoalsAndTheLogGoBackWithTheUniverseAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token);
        await using var anna = new BotClient("Anna", "anna-" + Guid.NewGuid().ToString("N"));
        await anna.ConnectAsync(server.Port, token);
        Guid before = Guid.NewGuid(), vessel = Guid.NewGuid();
        anna.ChangeGoal(GoalAction.Add, before, "Land on the Mun");
        await anna.WaitForAsync<GoalsSnapshot>(g => g.Goals.Count == 1, token);
        await server.TypeAsync("/savepoint before", "saved", token);

        anna.ChangeGoal(GoalAction.Tick, before);
        anna.ChangeGoal(GoalAction.Add, Guid.NewGuid(), "Plant a flag");
        await anna.WaitForAsync<GoalsSnapshot>(g => g.Goals.Count == 2, token);
        foreach (var situation in new[] { "ORBITING", "LANDED" }) anna.SendSituation(vessel, "Eagle", situation, "Mun");
        await server.WaitForLogAsync("the first landing there", token);

        anna.ArmExpectedDisconnect(_ => true);
        await server.GoBackAsync("before", token);
        await anna.ConnectAsync(server.Port, token);
        anna.RequestLogbook();
        var goal = (await anna.WaitForAsync<GoalsSnapshot>(_ => true, token)).Goals.Single();
        Assert.AreEqual(("Land on the Mun", false), (goal.Text, goal.Done));
        Assert.AreEqual(0, (await anna.WaitForAsync<LogSnapshot>(l => l.FromStart, token)).Entries.Count);
        foreach (var situation in new[] { "ORBITING", "LANDED" }) anna.SendSituation(vessel, "Eagle", situation, "Mun");
        Assert.IsTrue((await anna.WaitForAsync<LogSnapshot>(l => l.Entries.Count > 0, token)).Entries.Single().First, "the landing did not happen, so the next one is the first");
    }

    [TestMethod]
    public async Task AnEntryOfTheLogReachesEverybodyAlsoThoseWhoJoinLaterUnlessCraftAreHiddenAsync()
    {
        foreach (var hidden in new[] { false, true })
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            var token = deadline.Token;
            await using var server = await ServerProcess.StartAsync(TestContext, token, preset: hidden ? "rivals" : "bases");
            await using var anna = new BotClient("Anna", "anna-" + Guid.NewGuid().ToString("N"));
            await using var bob = new BotClient("Bob", "bob-" + Guid.NewGuid().ToString("N"));
            await anna.ConnectAsync(server.Port, token);
            anna.RequestLogbook();
            Assert.IsTrue((await anna.WaitForAsync<LogSnapshot>(_ => true, token)).FromStart);
            var vessel = Guid.NewGuid();
            anna.SendSituation(vessel, "Eagle", "ORBITING", "Mun");
            anna.SendSituation(vessel, "Eagle", "LANDED", "Mun");
            var entry = (await anna.WaitForAsync<LogSnapshot>(l => l.Entries.Count > 0, token)).Entries.Single();
            Assert.AreEqual((MissionLogKind.Landing, "Anna", "Eagle", "Mun", true), (entry.Kind, entry.Player, entry.Subject, entry.Body, entry.First));

            await bob.ConnectAsync(server.Port, token);
            bob.RequestLogbook();
            Assert.AreEqual(hidden ? 0 : 1, (await bob.WaitForAsync<LogSnapshot>(l => l.FromStart, token)).Entries.Count);
        }
    }

    private static async Task<AgencySyncSnapshot> JoinAsync(BotClient guest, BotClient owner, ServerProcess server, CancellationToken token)
    {
        owner.ArmExpectedDisconnect(reason => reason.Contains("Reconnecting", StringComparison.Ordinal));
        owner.CreateAgency("Common");
        await owner.WaitForDisconnectAsync(token);
        var agency = (await owner.ConnectAsync(server.Port, token)).MyAgencyId;
        guest.RequestJoin(agency);
        await owner.WaitForAsync<JoinRequestSnapshot>(r => r.AgencyId == agency, token);
        guest.ArmExpectedDisconnect(reason => reason.Contains("Reconnecting", StringComparison.Ordinal));
        owner.ApproveJoin(agency, guest.Identity);
        await guest.WaitForDisconnectAsync(token);
        var sync = await guest.ConnectAsync(server.Port, token);
        Assert.AreEqual(agency, sync.MyAgencyId);
        return sync;
    }
}
