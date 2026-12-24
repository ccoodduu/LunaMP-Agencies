using HeadlessTest.Infrastructure;
using LmpCommon.Enums;
using LmpCommon.Ksc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// Everybody knows who is in which building at the space center, also who joins while somebody is inside.
/// </summary>
[TestClass]
[DoNotParallelize]
public class BuildingsTest
{
    public TestContext TestContext { get; set; }

    [TestMethod]
    public async Task ThePlayersHearWhoIsInABuildingAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Career);
        await using var visitor = new BotClient("Visitor", "visitor-" + Guid.NewGuid().ToString("N"));
        await using var watcher = new BotClient("Watcher", "watcher-" + Guid.NewGuid().ToString("N"));
        await visitor.ConnectAsync(server.Port, token);
        visitor.SendStatus("Building in VAB", "", KscBuilding.VehicleAssembly);
        visitor.SendStatus("In Research and Development", "Jebediah Kerman", KscBuilding.Research);
        visitor.RequestLocks();
        await visitor.WaitForAsync<LocksSnapshot>(_ => true, token); // the server has handled what was sent before

        await watcher.ConnectAsync(server.Port, token);
        watcher.RequestStatuses();
        await watcher.WaitForAsync<BuildingSnapshot>(s => s.Player == visitor.Name && s.Building == KscBuilding.Research, token);
        visitor.SendStatus("Landed on Kerbin", "Jebediah Kerman");
        await watcher.WaitForAsync<BuildingSnapshot>(s => s.Player == visitor.Name && s.Building == KscBuilding.None, token);
    }
}
