using HeadlessTest.Infrastructure;
using LmpCommon.Message.Data.Warp;
using LmpCommon.Time;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// The shared clock over the network: consent, one plan for everybody, and the server knows the time for those who join later.
/// The rules themselves are tested in LmpCommonTest.
/// </summary>
[TestClass]
[DoNotParallelize]
public class SharedClockTest
{
    public TestContext TestContext { get; set; }

    [TestMethod]
    public async Task PlayersWarpTogetherAndANewcomerGetsTheSameTimeAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token);
        await using var anna = new BotClient("Anna", "anna-" + Guid.NewGuid().ToString("N"));
        await using var bob = new BotClient("Bob", "bob-" + Guid.NewGuid().ToString("N"));
        await using var late = new BotClient("Late", "late-" + Guid.NewGuid().ToString("N"));

        await anna.ConnectAsync(server.Port, token);
        await bob.ConnectAsync(server.Port, token);
        bob.SharedClock(SharedClockAction.Ready);
        await bob.WaitForAsync<SharedClockSnapshot>(_ => true, token);
        anna.SharedClock(SharedClockAction.Ready);
        await anna.WaitForAsync<SharedClockSnapshot>(s => s.State == SharedClockState.Idle, token);

        anna.SharedClock(SharedClockAction.Propose, rate: 1000);
        var asked = await bob.WaitForAsync<SharedClockSnapshot>(s => s.State == SharedClockState.Proposed, token);
        Assert.AreEqual("Anna", asked.Proposer);
        CollectionAssert.AreEqual(new[] { "Bob" }, asked.Missing.ToArray());

        bob.SharedClock(SharedClockAction.Accept, asked.Id);
        var warping = await anna.WaitForAsync<SharedClockSnapshot>(s => s.State == SharedClockState.Warping, token);
        Assert.AreEqual(1000, warping.Segment.Rate);
        Assert.AreEqual(warping.Segment, (await bob.WaitForAsync<SharedClockSnapshot>(s => s.State == SharedClockState.Warping, token)).Segment);

        bob.SharedClock(SharedClockAction.Limit, rate: 50);
        var slower = await anna.WaitForAsync<SharedClockSnapshot>(s => s.Segment.Rate == 50, token);
        Assert.AreEqual("Bob", slower.Slowest);

        anna.CreateSubspace(1e9);
        await late.ConnectAsync(server.Port, token);
        late.SharedClock(SharedClockAction.Ready);
        await late.WaitForAsync<SharedClockSnapshot>(s => s.State == SharedClockState.Warping && s.Segment.Rate == 50, token);

        bob.SharedClock(SharedClockAction.Stop, slower.Id);
        var stopped = await anna.WaitForAsync<SharedClockSnapshot>(s => s.Notice == SharedClockNotice.Stopped, token);
        Assert.AreEqual(1, stopped.Segment.Rate);
        await Task.Delay(TimeSpan.FromSeconds(SharedClock.LeadSeconds + 0.3), token);

        late.RequestSubspaces();
        var subspaces = await late.WaitForAsync<SubspacesSnapshot>(_ => true, token);
        Assert.AreEqual(1, subspaces.Times.Count, "a client cannot make a time of its own");
        Assert.AreEqual(stopped.Segment.Time - stopped.Segment.Start, subspaces.Times[0], 0.001);
        Assert.IsTrue(subspaces.Times[0] > 0, "time passed faster than on the server clock");

        anna.SharedClock(SharedClockAction.Propose, rate: 3, physics: true);
        asked = await bob.WaitForAsync<SharedClockSnapshot>(s => s.State == SharedClockState.Proposed && s.Id > asked.Id, token);
        bob.SharedClock(SharedClockAction.Accept, asked.Id);
        late.SharedClock(SharedClockAction.Accept, asked.Id);
        await anna.WaitForAsync<SharedClockSnapshot>(s => s.Segment.Physics && s.Segment.Rate == 3, token);
        late.SharedClock(SharedClockAction.PhysicsLimit, rate: 2);
        Assert.AreEqual("Late", (await anna.WaitForAsync<SharedClockSnapshot>(s => s.Segment.Physics && s.Segment.Rate == 2, token)).Slowest);
    }
}
