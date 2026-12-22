using HeadlessTest.Infrastructure;
using LmpCommon.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// A joining client can only apply the career values its game mode has. The KSP client loses the connection on any other
/// one, so nobody could join a sandbox or science server.
/// </summary>
[TestClass]
[DoNotParallelize]
public class GameModeProgressTest
{
    public TestContext TestContext { get; set; }

    [DataTestMethod]
    [DataRow(GameMode.Sandbox, "")]
    [DataRow(GameMode.Science, "science")]
    [DataRow(GameMode.Career, "funds,reputation,science")]
    public async Task JoiningClientOnlyGetsProgressOfItsGameModeAsync(GameMode mode, string expected)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = mode);
        await using var bot = new BotClient("Joiner", "joiner-" + Guid.NewGuid().ToString("N"));

        await bot.ConnectAsync(server.Port, token);
        bot.RequestScenarios();
        await bot.WaitForAsync<ScenarioSnapshot>(_ => true, token);
        // The values follow the scenarios on another channel, so no later reply proves that they have all arrived.
        await Task.Delay(TimeSpan.FromSeconds(1), token);

        Assert.AreEqual(expected, string.Join(",", bot.ProgressKinds.Distinct().OrderBy(kind => kind)));
    }
}
