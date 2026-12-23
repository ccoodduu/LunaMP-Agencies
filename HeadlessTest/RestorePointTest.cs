using HeadlessTest.Infrastructure;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Warp;
using LmpCommon.Time;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// A host saves a restore point and goes back to it with a real server. The rules for names and thinning out, and what happens when
/// going back is interrupted, are tested in ServerTest.
/// </summary>
[TestClass]
[DoNotParallelize]
public class RestorePointTest
{
    public TestContext TestContext { get; set; }

    private static readonly Guid Station = Guid.NewGuid(), Doomed = Guid.NewGuid();

    [TestMethod]
    public async Task GoingBackBringsVesselsAndTimeOfThePointAlsoTwiceAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var anna = Bot("Anna");
        await using var bob = Bot("Bob");
        await anna.ConnectAsync(server.Port, token);
        await bob.ConnectAsync(server.Port, token);
        await LaunchAsync(anna, bob, Station, token);
        await LaunchAsync(anna, bob, Doomed, token);

        var saved = await anna.UniversalTimeAsync(token);
        await server.TypeAsync("/savepoint before the crash", "saved", token);
        Guid[] launched = { Guid.NewGuid(), Guid.NewGuid() };
        for (var round = 0; round < 2; round++)
        {
            anna.RemoveVessel(Doomed);
            await bob.WaitForAsync<VesselRemoveSnapshot>(s => s.VesselId == Doomed, token);
            await LaunchAsync(anna, bob, launched[round], token);
            await WarpAsync(anna, token);
            Assert.IsTrue(await anna.UniversalTimeAsync(token) - saved > 500, "the clock is far from the point, so the test proves something");

            foreach (var bot in new[] { anna, bob }) bot.ArmExpectedDisconnect(reason => reason.Contains("goes back to") && reason.Contains("before the crash"));
            await server.GoBackAsync("before the crash", token);
            foreach (var bot in new[] { anna, bob }) await bot.WaitForDisconnectAsync(token);
            await AssertVesselsAsync(server, anna, token, Station, Doomed);
            await bob.ConnectAsync(server.Port, token);
            var time = await anna.UniversalTimeAsync(token) - saved;
            Assert.IsTrue(time is > -0.5 and < 10, $"the clock is {time:F1} s after the point");
        }

        // What was thrown away in the second round can come back too.
        foreach (var bot in new[] { anna, bob }) bot.ArmExpectedDisconnect(_ => true);
        await server.TypeAsync("/listpoints", "(before going back)", token);
        await server.GoBackAsync("1", token);
        await AssertVesselsAsync(server, anna, token, Station, launched[1]);
        Assert.IsTrue(await anna.UniversalTimeAsync(token) - saved > 500);
    }

    [TestMethod]
    public async Task ADamagedPointIsRefusedAndNobodyNoticesAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var anna = Bot("Anna");
        await using var bob = Bot("Bob");
        await anna.ConnectAsync(server.Port, token);
        await bob.ConnectAsync(server.Port, token);
        await server.TypeAsync("/savepoint empty", "saved", token);
        await LaunchAsync(anna, bob, Station, token);

        var zip = Directory.GetFiles(Path.Combine(server.Root, "RestorePoints"), "* empty.zip").Single();
        var bytes = await File.ReadAllBytesAsync(zip, token);
        for (var i = 100; i < 200; i++) bytes[bytes.Length / 2 + i] ^= 0x55;
        await File.WriteAllBytesAsync(zip, bytes, token);

        await server.TypeAsync("/goback empty", "Nothing has changed", token);
        await LaunchAsync(anna, bob, Doomed, token); // still connected
        await AssertVesselsAsync(server, null, token, Station, Doomed);

        // A disk can fail between the check and the restart.
        await server.KillAsync(token);
        foreach (var bot in new[] { anna, bob }) bot.ArmExpectedDisconnect(_ => true);
        await File.WriteAllTextAsync(Path.Combine(server.Root, "RestorePoints", "GoBackTo.txt"), Path.GetFileName(zip), token);
        await server.StartAgainAsync(token);
        StringAssert.Contains(server.LogTail, "the universe is as before");
        await AssertVesselsAsync(server, anna, token, Station, Doomed);
    }

    [TestMethod]
    public async Task AServerThatDoesNotStartGoesBackFromTheCommandLineAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, preset: "bases");
        await using var anna = Bot("Anna");
        await anna.ConnectAsync(server.Port, token);
        anna.UploadVessel(Station, AgencyVesselOwnershipTest.FixtureVessel(Station, "Station", 1001));
        while (!File.Exists(Path.Combine(server.Root, "Universe/AgencyVesselOwnership.json"))) await Task.Delay(50, token);
        await server.TypeAsync("/savepoint works", "saved", token);

        await server.KillAsync(token);
        anna.ArmExpectedDisconnect(_ => true);
        await File.WriteAllTextAsync(Path.Combine(server.Root, "Universe/AgencyVesselOwnership.json"), "{ damaged", token);
        await server.StartAgainAsync(token, answer: "go back to a restore point");
        // A service or a container starts it again then. In a window on Windows it waits, so that somebody can read the reason.
        if (!OperatingSystem.IsWindows()) Assert.AreEqual(1, await server.WaitForExitAsync(token));

        await File.WriteAllTextAsync(Path.Combine(server.Root, "Universe/Subspace.txt"), "0:damaged too", token);
        await server.StartAgainAsync(token, options: new[] { "--goback", "works" });
        Assert.AreEqual(0, server.UpdateChecks, "going back must not install another build");
        await AssertVesselsAsync(server, anna, token, Station);

        await server.KillAsync(token);
        anna.ArmExpectedDisconnect(_ => true);
        Directory.Delete(Path.Combine(server.Root, "Universe"), true);
        await server.StartAgainAsync(token, options: new[] { "--goback", "works" });
        await AssertVesselsAsync(server, anna, token, Station);
    }

    /// <summary>
    /// The power fails while the server goes back. Its next start finishes that, however far it came. Many files make every step long
    /// enough to be hit.
    /// </summary>
    [TestMethod]
    public async Task AServerThatIsKilledWhileItGoesBackFinishesThatAsync()
    {
        const int Files = 1500;
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        string universe = Path.Combine(server.Root, "Universe"), swap = Path.Combine(universe, ".going-back"), points = Path.Combine(server.Root, "RestorePoints");
        async Task FillAsync(string text) { for (var i = 0; i < Files; i++) await File.WriteAllTextAsync(Path.Combine(universe, $"file{i}.txt"), text, token); }
        await FillAsync("old");
        await server.TypeAsync("/savepoint old", "saved", token);
        var zip = Path.GetFileName(Directory.GetFiles(points, "* old.zip").Single());

        int Count(string folder)
        {
            try { return Directory.GetFileSystemEntries(Path.Combine(swap, folder)).Length; }
            catch (DirectoryNotFoundException) { return -1; }
        }

        var steps = new (string Name, Func<bool> Now)[]
        {
            ("the zip is being unpacked", () => Count("unpacking") > Files / 3),
            ("the old universe moves out", () => Count("leaving") > Files / 3),
            ("the new universe moves in", () => Count("arriving") is >= 0 and < Files * 2 / 3),
            ("the old universe is being deleted", () => Count("arriving") == 0 && Count("leaving") < Files * 2 / 3)
        };
        foreach (var (name, now) in steps)
        {
            for (var attempt = 0; attempt < 3 && !Directory.Exists(swap); attempt++)
            {
                await server.KillAsync(token);
                await FillAsync("new");
                await File.WriteAllTextAsync(Path.Combine(universe, "added.txt"), "new", token);
                await File.WriteAllTextAsync(Path.Combine(points, "GoBackTo.txt"), zip, token);
                var began = false;
                await server.KillWhenAsync(() =>
                {
                    var under = Directory.Exists(swap);
                    var tooLate = began && !under;
                    began |= under;
                    return tooLate || now();
                }, token);
            }

            TestContext.WriteLine($"{name}: killed with {string.Join(", ", new[] { "unpacking", "complete", "leaving", "arriving" }.Where(f => Count(f) >= 0).Select(f => $"{Count(f)} in {f}"))}");
            Assert.IsTrue(Directory.Exists(swap), $"{name}: always too late, so this proves nothing");

            await server.StartAgainAsync(token);
            Assert.IsFalse(Directory.Exists(swap), name);
            Assert.IsFalse(File.Exists(Path.Combine(universe, "added.txt")), name);
            Assert.AreEqual(Files, Enumerable.Range(0, Files).Count(i => File.ReadAllText(Path.Combine(universe, $"file{i}.txt")) == "old"), name);
        }
    }

    [TestMethod]
    public async Task ThereIsAPointWhenTheLastPlayerLeavesAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token);
        await using var anna = Bot("Anna");
        await anna.ConnectAsync(server.Port, token);
        await Task.Delay(1500, token);
        var folder = Path.Combine(server.Root, "RestorePoints");
        Assert.IsFalse(Directory.Exists(folder) && Directory.GetFiles(folder).Length > 0, "nothing to save before");
        await anna.DisconnectForReconnectAsync(token);
        while (!Directory.Exists(folder) || Directory.GetFiles(folder, "*(auto).zip").Length == 0) await Task.Delay(50, token);
    }

    private static BotClient Bot(string name) => new(name, name.ToLowerInvariant() + "-" + Guid.NewGuid().ToString("N"));

    private static async Task LaunchAsync(BotClient from, BotClient to, Guid vessel, CancellationToken token)
    {
        var part = (uint)Math.Abs(vessel.GetHashCode() / 2);
        from.UploadVessel(vessel, AgencyVesselOwnershipTest.FixtureVessel(vessel, "Vessel", part));
        await to.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == vessel, token);
    }

    /// <summary>The only player who is ready needs nobody's consent.</summary>
    private static async Task WarpAsync(BotClient player, CancellationToken token)
    {
        player.SharedClock(SharedClockAction.Ready);
        player.SharedClock(SharedClockAction.Propose, rate: 1000);
        var warp = await player.WaitForAsync<SharedClockSnapshot>(s => s.State == SharedClockState.Warping, token);
        await Task.Delay(1500, token);
        player.SharedClock(SharedClockAction.Stop, warp.Id);
        await player.WaitForAsync<SharedClockSnapshot>(s => s.Notice == SharedClockNotice.Stopped, token);
        await Task.Delay(TimeSpan.FromSeconds(SharedClock.LeadSeconds + 0.3), token);
    }

    /// <summary>Exactly these are on the server, and a player who joins gets them.</summary>
    private static async Task AssertVesselsAsync(ServerProcess server, BotClient player, CancellationToken token, params Guid[] vessels)
    {
        if (player == null) await server.TypeAsync("/backup now", "Manual backup completed", token);
        CollectionAssert.AreEquivalent(vessels.Select(v => v.ToString()).ToArray(),
            Directory.GetFiles(Path.Combine(server.Root, "Universe/Vessels")).Select(Path.GetFileNameWithoutExtension).ToArray());
        if (player == null) return;
        await player.ConnectAsync(server.Port, token);
        player.RequestVessels();
        foreach (var vessel in vessels) await player.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == vessel, token);
    }
}
