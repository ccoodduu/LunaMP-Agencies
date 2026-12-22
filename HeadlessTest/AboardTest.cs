using HeadlessTest.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// Several players aboard one vessel: who is which kerbal, who hears where they are, and who flies.
/// </summary>
[TestClass]
[DoNotParallelize]
public class AboardTest
{
    private static readonly Guid Station = Guid.NewGuid();

    public TestContext TestContext { get; set; }

    [TestMethod]
    public async Task AKerbalIsOnePlayerAndALaterJoinerKnowsWhoAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token);
        await using var pilot = Bot("Pilot");
        await using var passenger = Bot("Passenger");
        await pilot.ConnectAsync(server.Port, token);
        await passenger.ConnectAsync(server.Port, token);

        pilot.AcquireAvatar("Jebediah Kerman");
        await passenger.WaitForAsync<AvatarSnapshot>(s => s.Taken && s.Player == "Pilot" && s.Kerbal == "Jebediah Kerman", token);

        passenger.AcquireAvatar("Jebediah Kerman");
        await passenger.WaitForAsync<AvatarSnapshot>(s => s.Taken && s.Player == "Pilot" && s.Kerbal == "Jebediah Kerman", token);
        passenger.AcquireAvatar("Bill Kerman");
        await pilot.WaitForAsync<AvatarSnapshot>(s => s.Taken && s.Player == "Passenger" && s.Kerbal == "Bill Kerman", token);

        // Taking another kerbal frees the old one.
        pilot.AcquireAvatar("Bob Kerman");
        await passenger.WaitForAsync<AvatarSnapshot>(s => s.Taken && s.Player == "Pilot" && s.Kerbal == "Bob Kerman", token);

        await using var late = Bot("Late");
        await late.ConnectAsync(server.Port, token);
        late.RequestLocks();
        var locks = (await late.WaitForAsync<LocksSnapshot>(_ => true, token)).Locks.Where(l => l.StartsWith("Avatar")).OrderBy(l => l);
        Assert.AreEqual("Avatar - Bill Kerman - Passenger, Avatar - Bob Kerman - Pilot", string.Join(", ", locks));

        await passenger.DisconnectForReconnectAsync(token);
        await pilot.WaitForAsync<AvatarSnapshot>(s => !s.Taken && s.Kerbal == "Bill Kerman", token);
    }

    [TestMethod]
    public async Task OnlyThoseAboardHearWhereAPlayerIsAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token);
        await using var walker = Bot("Walker");
        await using var aboard = Bot("Aboard");
        await using var elsewhere = Bot("Elsewhere");
        foreach (var bot in new[] { walker, aboard, elsewhere }) await bot.ConnectAsync(server.Port, token);

        elsewhere.SendAboard(Guid.NewGuid(), "Valentina Kerman", 0);
        aboard.SendAboard(Station, "Bill Kerman", 1);
        await Task.Delay(200, token);
        walker.SendAboard(Station, "Bob Kerman", 2.5f);
        var seen = await aboard.WaitForAsync<AboardSnapshot>(s => s.Player == "Walker", token);
        Assert.AreEqual((Station, "Bob Kerman", 2.5f), (seen.VesselId, seen.Kerbal, seen.X));

        aboard.SendAboard(Station, "Bill Kerman", 1.5f);
        await walker.WaitForAsync<AboardSnapshot>(s => s.Player == "Aboard" && s.X == 1.5f, token);

        await walker.DisconnectForReconnectAsync(token);
        await aboard.WaitForAsync<AboardSnapshot>(s => s.Player == "Walker" && s.VesselId == Guid.Empty, token);
        Assert.IsFalse(elsewhere.Transcript.Contains(nameof(AboardSnapshot)), elsewhere.Transcript);
    }

    [TestMethod]
    public async Task ThePilotGivesTheControlsToAPlayerAboardAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token);
        await using var pilot = Bot("Pilot");
        await using var passenger = Bot("Passenger");
        await using var stranger = Bot("Stranger");
        foreach (var bot in new[] { pilot, passenger, stranger }) await bot.ConnectAsync(server.Port, token);
        pilot.AcquireControl(Station);
        await passenger.WaitForAsync<ControlSnapshot>(s => s.Granted && s.Player == "Pilot", token);
        pilot.SendAboard(Station, "Jebediah Kerman", 0);
        passenger.SendAboard(Station, "Bill Kerman", 0);
        await Task.Delay(200, token);

        // Neither a stranger nor the passenger can take the controls by answering for the pilot, and a stranger cannot get them.
        stranger.RequestControl(Station);
        stranger.AnswerControl(Station, "Passenger", true);
        passenger.AnswerControl(Station, "Passenger", true);
        pilot.AnswerControl(Station, "Stranger", true);

        passenger.RequestControl(Station);
        await pilot.WaitForAsync<ControlRequestSnapshot>(s => s.Player == "Passenger" && s.VesselId == Station, token);
        pilot.AnswerControl(Station, "Passenger", false);
        await passenger.WaitForAsync<ControlRefusedSnapshot>(s => s.VesselId == Station, token);

        passenger.RequestControl(Station);
        await pilot.WaitForAsync<ControlRequestSnapshot>(s => s.Player == "Passenger", token);
        pilot.AnswerControl(Station, "Passenger", true);
        await stranger.WaitForAsync<ControlSnapshot>(s => s.Granted && s.Player == "Passenger", token);

        // Giving them back needs no request.
        passenger.AnswerControl(Station, "Pilot", true);
        await stranger.WaitForAsync<ControlSnapshot>(s => s.Granted && s.Player == "Pilot", token);
        Assert.IsFalse(pilot.Transcript.Contains("Player = Stranger"), pilot.Transcript);
    }

    private static BotClient Bot(string name) => new(name, name + Guid.NewGuid().ToString("N"));
}
