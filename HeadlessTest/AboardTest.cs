using HeadlessTest.Infrastructure;
using LmpCommon.Aboard;
using LmpCommon.Locks;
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

    /// <summary>
    /// The player may come back from another computer, so the server knows it, and by the name.
    /// </summary>
    [TestMethod]
    public async Task WhoWasWhichKerbalSurvivesARestartOfTheServerAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token);
        await using var first = Bot("First");
        await using var second = Bot("Second");
        await first.ConnectAsync(server.Port, token);
        await second.ConnectAsync(server.Port, token);
        second.AcquireAvatar("Bill Kerman");
        await first.WaitForAsync<AvatarSnapshot>(s => s.Taken && s.Kerbal == "Bill Kerman", token);
        await second.DisconnectForReconnectAsync(token);
        await first.WaitForAsync<MemorySnapshot>(s => s.Players == "Bill Kerman was Second", token);
        await second.ConnectAsync(server.Port, token);
        // Tries the kerbal of the other player on the way, and is still aboard when the server stops.
        first.AcquireAvatar("Bill Kerman");
        first.AcquireAvatar("Jebediah Kerman");
        await second.WaitForAsync<AvatarSnapshot>(s => s.Taken && s.Kerbal == "Jebediah Kerman", token);
        await server.RestartAsync(null, token);

        await using var otherComputer = Bot("First");
        await otherComputer.ConnectAsync(server.Port, token);
        otherComputer.RequestLocks();
        var memory = await otherComputer.WaitForAsync<MemorySnapshot>(_ => true, token);
        Assert.AreEqual("Bill Kerman was Second, Jebediah Kerman was First", memory.Players);
        Assert.IsFalse((await otherComputer.WaitForAsync<LocksSnapshot>(_ => true, token)).Locks.Any(l => l.StartsWith("Avatar")), "who left is no kerbal any more");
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

        walker.AcquireAvatar("Bob Kerman");
        aboard.AcquireAvatar("Bill Kerman");
        await aboard.WaitForAsync<AvatarSnapshot>(s => s.Player == "Aboard", token);
        await aboard.WaitForAsync<AvatarSnapshot>(s => s.Player == "Walker", token);
        elsewhere.SendAboard(Guid.NewGuid(), "Valentina Kerman", 0);
        var seen = await RepeatUntilSeenAsync(aboard, s => s.Player == "Walker", token,
            () => aboard.SendAboard(Station, "Bill Kerman", 1), () => walker.SendAboard(Station, "Bob Kerman", 2.5f));
        Assert.AreEqual((Station, "Bob Kerman", 2.5f), (seen.VesselId, seen.Kerbal, seen.X));

        await RepeatUntilSeenAsync(walker, s => s.Player == "Aboard" && s.X == 1.5f, token, () => aboard.SendAboard(Station, "Bill Kerman", 1.5f));

        // Nobody may move the kerbal of somebody else.
        await RepeatUntilSeenAsync(aboard, s => s.Player == "Walker" && s.X == 4 && s.Kerbal == "", token, () => walker.SendAboard(Station, "Bill Kerman", 4));

        walker.MoveHatch(Station, 7, true);
        await aboard.WaitForAsync<HatchSnapshot>(s => s.VesselId == Station && s.Part == 7 && s.Open, token);
        walker.HoldProp(Station, 8, player: "Elsewhere");
        walker.HoldProp(Station, 9);
        var prop = await aboard.WaitForAsync<PropSnapshot>(_ => true, token);
        Assert.AreEqual((Station, "Walker", 9u, PropState.Held), (prop.VesselId, prop.Player, prop.Part, prop.State), "nobody speaks for somebody else");

        await walker.DisconnectForReconnectAsync(token);
        await aboard.WaitForAsync<AboardSnapshot>(s => s.Player == "Walker" && s.VesselId == Guid.Empty, token);
        Assert.IsFalse(elsewhere.Transcript.Contains(nameof(AboardSnapshot)) || elsewhere.Transcript.Contains(nameof(HatchSnapshot)) || elsewhere.Transcript.Contains(nameof(PropSnapshot)), elsewhere.Transcript);
    }

    [TestMethod]
    public async Task APlayerOfAnotherAgencyIsNobodyInTheVesselAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.AgencyVesselOwnership = true);
        await using var owner = Bot("Owner");
        await using var guest = Bot("Guest");
        await owner.ConnectAsync(server.Port, token);
        await guest.ConnectAsync(server.Port, token);
        var vessel = Guid.NewGuid();
        owner.UploadVessel(vessel, AgencyVesselOwnershipTest.FixtureVessel(vessel, "Station of the owner", 1001));
        await guest.WaitForAsync<OwnershipMapSnapshot>(s => s.Records.Any(r => r.VesselId == vessel), token);
        owner.AcquireAvatar("Bob Kerman");
        guest.AcquireAvatar("Bill Kerman");
        await guest.WaitForAsync<AvatarSnapshot>(s => s.Player == "Owner", token);
        await guest.WaitForAsync<AvatarSnapshot>(s => s.Player == "Guest", token);

        var seen = await RepeatUntilSeenAsync(owner, s => s.Player == "Guest", token,
            () => owner.SendAboard(vessel, "Bob Kerman", 0), () => guest.SendAboard(vessel, "Bill Kerman", 0));
        Assert.AreEqual("", seen.Kerbal);
        seen = await RepeatUntilSeenAsync(guest, s => s.Player == "Owner", token, () => owner.SendAboard(vessel, "Bob Kerman", 0));
        Assert.AreEqual("Bob Kerman", seen.Kerbal);
    }

    /// <summary>
    /// The pilot's game takes the kerbal out of the vessel, but it can be loading or have crashed.
    /// </summary>
    [TestMethod]
    public async Task APassengerGoesOutsideAndThePilotDoesNotHearOfItAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token);
        await using var pilot = Bot("Pilot");
        await using var passenger = Bot("Passenger");
        await pilot.ConnectAsync(server.Port, token);
        await passenger.ConnectAsync(server.Port, token);
        var station = Guid.NewGuid();
        var outside = Guid.NewGuid();
        string Vessel(Guid id, uint part, string type, params string[] crew) => AgencyVesselOwnershipTest.FixtureVessel(id, "Station", part)
            .Replace("type = Ship", "type = " + type).Replace("parent = 0\n", "parent = 0\n" + string.Concat(crew.Select(c => $"crew = {c}\n")));
        pilot.UploadVessel(station, Vessel(station, 1001, "Station", "Bill Kerman", "Bob Kerman"));
        await passenger.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == station, token);
        passenger.UploadVessel(outside, Vessel(outside, 1002, "EVA", "Bill Kerman"));
        await pilot.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == outside, token);

        await using var late = Bot("Late");
        await late.ConnectAsync(server.Port, token);
        late.RequestVessels();
        var received = await late.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == station, token);
        Assert.IsTrue(received.Text.Contains("Bob Kerman") && !received.Text.Contains("Bill Kerman"), received.Text);

        // Back inside. The pilot keeps the kerbal outside until the station arrives with it, so it has to hear of the station first.
        passenger.RemoveVessel(outside, station);
        passenger.UploadVessel(station, Vessel(station, 1001, "Station", "Bill Kerman", "Bob Kerman"));
        Assert.AreEqual(station, (await pilot.WaitForAsync<VesselRemoveSnapshot>(s => s.VesselId == outside, token)).Boarded);
        received = await pilot.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == station, token);
        Assert.IsTrue(received.Text.Contains("Bill Kerman"), received.Text);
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
        foreach (var (watcher, other) in new[] { (pilot, "Passenger"), (passenger, "Pilot") })
            await RepeatUntilSeenAsync(watcher, s => s.Player == other, token,
                () => pilot.SendAboard(Station, "Jebediah Kerman", 0), () => passenger.SendAboard(Station, "Bill Kerman", 0));

        // Neither a stranger nor the passenger can take the controls by answering for the pilot, and a stranger cannot get them.
        stranger.RequestControl(Station);
        stranger.AnswerControl(Station, "Passenger", true);
        passenger.AnswerControl(Station, "Passenger", true);
        pilot.AnswerControl(Station, "Stranger", true);

        passenger.RequestControl(Station);
        await pilot.WaitForAsync<ControlRequestSnapshot>(s => s.Player == "Passenger" && s.VesselId == Station, token);
        pilot.AnswerControl(Station, "Passenger", false);
        await passenger.WaitForAsync<ControlRefusedSnapshot>(s => s.VesselId == Station && !s.TimeIsOver, token);
        pilot.AnswerControl(Station, "Passenger", false, timeIsOver: true);
        await passenger.WaitForAsync<ControlRefusedSnapshot>(s => s.VesselId == Station && s.TimeIsOver, token);

        passenger.RequestControl(Station);
        await pilot.WaitForAsync<ControlRequestSnapshot>(s => s.Player == "Passenger", token);
        pilot.AnswerControl(Station, "Passenger", true);
        await stranger.WaitForAsync<ControlSnapshot>(s => s.Granted && s.Player == "Passenger", token);

        // Giving them back needs no request.
        passenger.AnswerControl(Station, "Pilot", true);
        await stranger.WaitForAsync<ControlSnapshot>(s => s.Granted && s.Player == "Pilot", token);
        Assert.IsFalse(pilot.Transcript.Contains("Player = Stranger"), pilot.Transcript);
    }

    [TestMethod]
    public async Task ThePilotGivesRolesAndOnlyTheyMayOrderAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token);
        await using var pilot = Bot("Pilot");
        await using var engineer = Bot("Engineer");
        await using var navigator = Bot("Navigator");
        var bots = new[] { pilot, engineer, navigator };
        foreach (var bot in bots) await bot.ConnectAsync(server.Port, token);
        pilot.AcquireControl(Station);
        await engineer.WaitForAsync<ControlSnapshot>(s => s.Granted && s.Player == "Pilot", token);
        void Aboard()
        {
            foreach (var bot in bots) bot.SendAboard(Station, string.Empty, 0);
        }

        Task Everybody(LockType role, string player, bool granted) => Task.WhenAll(bots.Select(b =>
            b.WaitForAsync<RoleSnapshot>(s => s.Role == role && s.Player == player && s.Granted == granted, token)));

        await RepeatUntilSeenAsync(pilot, s => s.Player == "Navigator", token, Aboard);
        await RepeatUntilSeenAsync(navigator, s => s.Player == "Engineer", token, Aboard);

        // Nobody takes a role, or gives one to anybody, but the pilot.
        engineer.AcquireRole(Station, LockType.Engineer);
        engineer.AnswerControl(Station, "Engineer", true, role: AboardRole.Engineer);
        engineer.Order(Station, OrderKind.Stage);
        engineer.RequestControl(Station, AboardRole.Engineer);
        await pilot.WaitForAsync<ControlRequestSnapshot>(s => s.Player == "Engineer" && s.Role == AboardRole.Engineer, token);
        Assert.IsFalse(pilot.Unread.Any(s => s is RoleSnapshot or OrderSnapshot));

        var given = Everybody(LockType.Engineer, "Engineer", true);
        pilot.AnswerControl(Station, "Engineer", true, role: AboardRole.Engineer);
        await given;
        given = Everybody(LockType.Navigator, "Navigator", true);
        pilot.AnswerControl(Station, "Navigator", true, role: AboardRole.Navigator);
        await given;
        navigator.Order(Station, OrderKind.Stage);
        navigator.Order(Station, OrderKind.Target, "Mun");
        Assert.AreEqual("Navigator Target Mun", Text(await pilot.WaitForAsync<OrderSnapshot>(_ => true, token)));
        engineer.Order(Station, OrderKind.Target, "Minmus");
        engineer.Order(Station, OrderKind.Field, "thrustPercentage", "50");
        Assert.AreEqual("Engineer Field thrustPercentage", Text(await pilot.WaitForAsync<OrderSnapshot>(_ => true, token)));
        pilot.Order(Station, OrderKind.Target, "Duna");
        Assert.AreEqual("Pilot Target Duna", Text(await navigator.WaitForAsync<OrderSnapshot>(_ => true, token)));

        await using var late = Bot("Late");
        await late.ConnectAsync(server.Port, token);
        late.RequestLocks();
        var locks = (await late.WaitForAsync<LocksSnapshot>(_ => true, token)).Locks;
        CollectionAssert.IsSubsetOf(new[] { $"Engineer - {Station} - Engineer", $"Navigator - {Station} - Navigator" }, locks.ToArray());

        // Back to the pilot: taken, with the controls, and with a player who leaves.
        given = Everybody(LockType.Engineer, "Engineer", false);
        pilot.AnswerControl(Station, "Engineer", false, role: AboardRole.Engineer);
        await given;
        given = Everybody(LockType.Navigator, "Navigator", false);
        pilot.AnswerControl(Station, "Navigator", true);
        await given;
        navigator.AnswerControl(Station, "Engineer", true, role: AboardRole.Engineer);
        await navigator.WaitForAsync<RoleSnapshot>(s => s.Granted && s.Player == "Engineer", token);
        engineer.SendAboard(Guid.Empty, string.Empty, 0);
        await navigator.WaitForAsync<RoleSnapshot>(s => !s.Granted && s.Player == "Engineer", token);

        static string Text(OrderSnapshot order) => $"{order.Player} {order.Kind} {order.Name}";
    }

    /// <summary>
    /// The game of the engineer hangs, so the server does not count the player as aboard, and the pilot still takes the role back.
    /// </summary>
    [TestMethod]
    public async Task ThePilotTakesARoleBackFromAGameThatHangsAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token);
        await using var pilot = Bot("Pilot");
        await using var engineer = Bot("Engineer");
        foreach (var bot in new[] { pilot, engineer }) await bot.ConnectAsync(server.Port, token);
        pilot.AcquireControl(Station);
        await engineer.WaitForAsync<ControlSnapshot>(s => s.Granted && s.Player == "Pilot", token);
        await RepeatUntilSeenAsync(pilot, s => s.Player == "Engineer", token, () => pilot.SendAboard(Station, string.Empty, 0), () => engineer.SendAboard(Station, string.Empty, 0));
        pilot.AnswerControl(Station, "Engineer", true, role: AboardRole.Engineer);
        await pilot.WaitForAsync<RoleSnapshot>(s => s.Granted && s.Player == "Engineer", token);
        pilot.Order(Station, OrderKind.Stage);
        await engineer.WaitForAsync<OrderSnapshot>(s => s.Player == "Pilot" && s.Kind == OrderKind.Stage, token);

        await Task.Delay(AboardRegister.ForgetAfter + TimeSpan.FromSeconds(1), token);
        pilot.AnswerControl(Station, "Engineer", true, role: AboardRole.Navigator);
        pilot.AnswerControl(Station, "Engineer", false, role: AboardRole.Engineer);
        var next = await pilot.WaitForAsync<RoleSnapshot>(_ => true, token);
        Assert.AreEqual((LockType.Engineer, false), (next.Role, next.Granted), "a player who is not there gets no role, but loses one");
    }

    /// <summary>
    /// The game of the pilot decides, so a question reaches the pilot, and the answer the player. When nobody flies the vessel any more, the server says it.
    /// </summary>
    [TestMethod]
    public async Task APlayerAsksToComeAboardAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token);
        await using var pilot = Bot("Pilot");
        await using var friend = Bot("Friend");
        await using var aboard = Bot("Aboard");
        foreach (var bot in new[] { pilot, friend, aboard }) await bot.ConnectAsync(server.Port, token);

        friend.Ride(RideKind.Ask, Station, "Pilot");
        var answer = await friend.WaitForAsync<RideSnapshot>(_ => true, token);
        Assert.AreEqual((Station, "Pilot", RideKind.Refuse, RideRefusal.NobodyFlies), (answer.VesselId, answer.Player, answer.Kind, answer.Refusal));
        friend.Ride(RideKind.Ask, Station, "Somebody who left");
        await friend.WaitForAsync<RideSnapshot>(s => s.Player == "Somebody who left" && s.Refusal == RideRefusal.NobodyFlies, token);

        pilot.AcquireControl(Station);
        await friend.WaitForAsync<ControlSnapshot>(s => s.Granted && s.Player == "Pilot", token);
        friend.Ride(RideKind.Ask, Station, "Pilot", player: "Aboard");
        friend.Ride(RideKind.Ask, Station, "Pilot", "Bill Kerman");
        var question = await pilot.WaitForAsync<RideSnapshot>(_ => true, token);
        Assert.AreEqual(("Friend", RideKind.Ask, "Bill Kerman"), (question.Player, question.Kind, question.Kerbal), "nobody asks for somebody else");
        pilot.Ride(RideKind.Welcome, Station, "Friend", "Bill Kerman");
        answer = await friend.WaitForAsync<RideSnapshot>(_ => true, token);
        Assert.AreEqual(("Pilot", RideKind.Welcome, "Bill Kerman"), (answer.Player, answer.Kind, answer.Kerbal));

        // Who is aboard already needs no invitation, and a flood of them reaches nobody.
        await RepeatUntilSeenAsync(pilot, s => s.Player == "Aboard", token, () => pilot.SendAboard(Station, string.Empty, 0), () => aboard.SendAboard(Station, string.Empty, 0));
        for (var i = 0; i < 5; i++) pilot.Ride(RideKind.Invite, Station, craft: "Mun Lander " + i);
        friend.Ride(RideKind.NotNow, Station, "Pilot");
        await pilot.WaitForAsync<RideSnapshot>(s => s.Player == "Friend" && s.Kind == RideKind.NotNow, token);
        Assert.AreEqual("Mun Lander 0", (await friend.WaitForAsync<RideSnapshot>(_ => true, token)).Craft);
        aboard.Ride(RideKind.GetOut, Station, "Pilot");
        await pilot.WaitForAsync<RideSnapshot>(s => s.Player == "Aboard" && s.Kind == RideKind.GetOut, token);
        Assert.IsFalse(friend.Unread.Concat(aboard.Unread).Any(s => s is RideSnapshot));
    }

    [TestMethod]
    public async Task NobodyComesAboardAVesselOfAnotherAgencyAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.AgencyVesselOwnership = true);
        await using var owner = Bot("Owner");
        await using var guest = Bot("Guest");
        await owner.ConnectAsync(server.Port, token);
        await guest.ConnectAsync(server.Port, token);
        var vessel = Guid.NewGuid();
        owner.UploadVessel(vessel, AgencyVesselOwnershipTest.FixtureVessel(vessel, "Rocket of the owner", 1001));
        await guest.WaitForAsync<OwnershipMapSnapshot>(s => s.Records.Any(r => r.VesselId == vessel), token);
        owner.AcquireControl(vessel);
        await guest.WaitForAsync<ControlSnapshot>(s => s.Granted && s.Player == "Owner", token);

        owner.Ride(RideKind.Invite, vessel, craft: "Rocket of the owner");
        guest.Ride(RideKind.Ask, vessel, "Owner");
        var answer = await guest.WaitForAsync<RideSnapshot>(_ => true, token);
        Assert.AreEqual((RideKind.Refuse, RideRefusal.NobodyFlies), (answer.Kind, answer.Refusal));
        Assert.IsFalse(owner.Unread.Any(s => s is RideSnapshot));
    }

    /// <summary>
    /// The messages can get lost and the server forgets those from before the receiver came aboard, so the client also repeats them.
    /// </summary>
    private static async Task<AboardSnapshot> RepeatUntilSeenAsync(BotClient by, Func<AboardSnapshot, bool> what, CancellationToken token, params Action[] send)
    {
        var seen = by.WaitForAsync(what, token);
        while (!seen.IsCompleted)
        {
            foreach (var message in send) message();
            await Task.WhenAny(seen, Task.Delay(100, token));
        }

        return await seen;
    }

    private static BotClient Bot(string name) => new(name, name + Guid.NewGuid().ToString("N"));
}
