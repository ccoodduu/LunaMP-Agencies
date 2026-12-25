using HeadlessTest.Infrastructure;
using LmpCommon.Maneuvers;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// The maneuvers of a pilot reach the others, and the server keeps them with the vessel.
/// </summary>
[TestClass]
[DoNotParallelize]
public class FlightPlanTest
{
    public TestContext TestContext { get; set; }

    [TestMethod]
    public Task ThePlanIsSavedWithTheVesselAsync() => PlanIsSavedAsync(false);

    [TestMethod]
    public Task ThePlanIsSavedWithAVesselOfAnAgencyAsync() => PlanIsSavedAsync(true);

    private async Task PlanIsSavedAsync(bool owned)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.AgencyVesselOwnership = owned);
        await using var pilot = Bot("Pilot");
        await using var other = Bot("Other");
        await pilot.ConnectAsync(server.Port, token);
        await other.ConnectAsync(server.Port, token);
        var vessel = Guid.NewGuid();
        var empty = AgencyVesselOwnershipTest.FixtureVessel(vessel, "Moon ship", 1001);
        pilot.UploadVessel(vessel, empty);
        await other.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == vessel, token);
        await SavedPlanAsync(other, vessel, string.Empty, token);

        var burn = new PlannedManeuver(5000.25, 0, -1.5, 860);
        pilot.SendPlan(vessel, burn, new PlannedManeuver(9000, 0, 0, -300));
        var seen = await other.WaitForAsync<FlightPlanSnapshot>(s => s.VesselId == vessel, token);
        Assert.AreEqual(2, seen.Maneuvers.Count);
        Assert.AreEqual(burn, seen.Maneuvers[0]);
        await SavedPlanAsync(other, vessel, "5000.25 0,-1.5,860 9000 0,0,-300", token);

        // Nothing that other games could not draw.
        pilot.SendPlan(vessel, new PlannedManeuver(double.NaN, 0, 0, 1));
        pilot.SendPlan(vessel, new PlannedManeuver[PlannedManeuver.MaxCount + 1]);

        // KSP has no nodes in a vessel that opens or closes at this moment.
        pilot.UploadVessel(vessel, empty);
        await other.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == vessel, token);
        await SavedPlanAsync(other, vessel, "5000.25 0,-1.5,860 9000 0,0,-300", token);

        if (owned)
        {
            other.SendPlan(vessel, burn);
            await Task.Delay(500, token);
            await SavedPlanAsync(other, vessel, "5000.25 0,-1.5,860 9000 0,0,-300", token);
        }

        pilot.SendPlan(vessel);
        Assert.AreEqual(0, (await other.WaitForAsync<FlightPlanSnapshot>(s => s.VesselId == vessel, token)).Maneuvers.Count);
        await SavedPlanAsync(other, vessel, string.Empty, token);
    }

    /// <summary>
    /// The game that docks sends the joined vessel, often without the plan of the station that somebody else saved there.
    /// </summary>
    [TestMethod]
    public async Task ThePlanOfAStationSurvivesADockingAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.AgencyVesselOwnership = true);
        await using var pilot = Bot("Pilot");
        await using var other = Bot("Other");
        await pilot.ConnectAsync(server.Port, token);
        await other.ConnectAsync(server.Port, token);
        Guid station = Guid.NewGuid(), ship = Guid.NewGuid();
        foreach (var (vessel, part) in new[] { (station, 1001u), (ship, 2001u) })
        {
            pilot.UploadVessel(vessel, AgencyVesselOwnershipTest.FixtureVessel(vessel, "Craft", part));
            await other.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == vessel, token);
        }
        pilot.SendPlan(station, new PlannedManeuver(5000, 0, 0, 860));
        await SavedPlanAsync(other, station, "5000 0,0,860", token);
        pilot.AcquireControl(ship);
        await other.WaitForAsync<ControlSnapshot>(s => s.VesselId == ship && s.Granted, token);

        pilot.CompleteDock(Guid.NewGuid(), Guid.Empty, station, 1001, ship, 2001, AgencyVesselOwnershipTest.FixtureVessel(station, "Docked", 1001, 2001));
        var docked = await other.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == station && s.Text.Contains("uid = 2001"), token);
        StringAssert.Contains(docked.Text, "dV = 0,0,860");
        await SavedPlanAsync(other, station, "5000 0,0,860", token);
    }

    /// <summary>
    /// What a player gets who joins now. The server writes it down after it passed it on.
    /// </summary>
    private static async Task SavedPlanAsync(BotClient bot, Guid vessel, string expected, CancellationToken token)
    {
        string saved = null;
        for (var attempt = 0; attempt < 20; attempt++)
        {
            bot.RequestVessels();
            // The server passes a vessel on before it has stored it, and does not answer about one that it does not have yet.
            using var answer = CancellationTokenSource.CreateLinkedTokenSource(token);
            answer.CancelAfter(1000);
            string text;
            try { text = (await bot.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == vessel, answer.Token)).Text; }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { continue; }

            var plan = text.Substring(text.IndexOf("FLIGHTPLAN", StringComparison.Ordinal));
            plan = plan.Substring(0, plan.IndexOf("CTRLSTATE", StringComparison.Ordinal));
            saved = string.Join(" ", plan.Split('\n').Where(l => l.Contains('=')).Select(l => l.Split('=')[1].Trim()));
            if (saved == expected) return;
            await Task.Delay(50, token);
        }
        Assert.AreEqual(expected, saved);
    }

    private static BotClient Bot(string name) => new(name, name + Guid.NewGuid().ToString("N"));
}
