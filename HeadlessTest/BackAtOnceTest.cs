using HeadlessTest.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// A player whose game crashed, or whose goodbye was lost on the way, does not wait until the server notices (30 s).
/// </summary>
[TestClass]
[DoNotParallelize]
public class BackAtOnceTest
{
    public TestContext TestContext { get; set; }

    [TestMethod]
    public async Task APlayerComesBackAfterACrashAndNobodyElseTakesThePlaceAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token);
        await using var other = Bot("Other", "other");
        await using var player = Bot("Player", "player");
        await other.ConnectAsync(server.Port, token);
        using var line = new Line(server.Port);
        await player.ConnectAsync(line.Port, token);

        await using (var impostor = Bot("Player", "player"))
        {
            await Task.Delay(4000, token);
            StringAssert.Contains(await impostor.ConnectRefusedAsync(server.Port, token), "still connected", "The player still answers");
        }

        line.Cut();
        await Task.Delay(4500, token);
        await using (var stranger = Bot("Player", "stranger"))
            StringAssert.Contains(await stranger.ConnectRefusedAsync(server.Port, token), "already taken");

        await using var back = Bot("Player", "player");
        await back.ConnectAsync(server.Port, token);
        back.AcquireKerbal("Jebediah Kerman");
        await other.WaitForAsync<KerbalLockSnapshot>(s => s.Player == "Player", token);
        server.ThrowIfExited();
    }

    private static BotClient Bot(string name, string identity) => new(name, identity + "-identity");
}
