using HeadlessTest.Infrastructure;
using LmpCommon.Agency;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// With vessels that belong to agencies the server confirms each docking. Over a slow line its answer can differ from what the
/// player saw. That never ends the connection: the docking still counts, or the player gets both vessels back.
/// </summary>
[TestClass]
[DoNotParallelize]
public class DockingRecoveryTest
{
    public TestContext TestContext { get; set; }

    private readonly CancellationTokenSource _deadline = new(TimeSpan.FromMinutes(1));
    private readonly Guid _station = Guid.NewGuid(), _ship = Guid.NewGuid();
    private ServerProcess _server;
    private BotClient _host, _guest;

    private async Task StartAsync(int grantSeconds = 30)
    {
        _server = await ServerProcess.StartAsync(TestContext, _deadline.Token, settings =>
        {
            settings.AgencyVesselOwnership = true;
            settings.AgencyDockGrantTimeoutSeconds = grantSeconds;
        });
        _host = new BotClient("Host", "host-" + Guid.NewGuid().ToString("N"));
        _guest = new BotClient("Guest", "guest-" + Guid.NewGuid().ToString("N"));
        await LaunchAsync(_host, _guest, _station, 1001);
        await LaunchAsync(_guest, _host, _ship, 2001);
    }

    private async Task LaunchAsync(BotClient pilot, BotClient other, Guid vessel, uint part)
    {
        await pilot.ConnectAsync(_server.Port, _deadline.Token);
        if (pilot == _host) await other.ConnectAsync(_server.Port, _deadline.Token);
        pilot.UploadVessel(vessel, AgencyVesselOwnershipTest.FixtureVessel(vessel, "Fixture", part));
        await other.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == vessel, _deadline.Token);
        pilot.AcquireControl(vessel, true);
        await pilot.WaitForAsync<ControlSnapshot>(s => s.VesselId == vessel && s.Player == pilot.Name && s.Granted, _deadline.Token);
    }

    [TestCleanup]
    public async Task StopAsync()
    {
        foreach (var bot in new[] { _host, _guest }) if (bot != null) await bot.DisposeAsync();
        if (_server != null) await _server.DisposeAsync();
        _deadline.Dispose();
    }

    private async Task<Guid> GetPermissionAsync()
    {
        var request = _guest.RequestDock(_ship, _station);
        await _host.WaitForAsync<DockStatusSnapshot>(s => s.RequestId == request && s.Status == DockConsentStatus.Pending, _deadline.Token);
        _host.AnswerDock(request, true);
        return (await _guest.WaitForAsync<DockStatusSnapshot>(s => s.RequestId == request && s.Status == DockConsentStatus.Granted, _deadline.Token)).GrantId;
    }

    private async Task<DockStatusSnapshot> DockAsync(BotClient bot, Guid grant, bool finished = true)
    {
        var operation = Guid.NewGuid();
        bot.CompleteDock(operation, grant, _station, 1001, _ship, 2001,
            finished ? AgencyVesselOwnershipTest.FixtureVessel(_station, "Docked", 1001, 2001) : "");
        return await bot.WaitForAsync<DockStatusSnapshot>(s => s.OperationId == operation, _deadline.Token);
    }

    [TestMethod]
    public async Task ADockingCountsWhenItsMessageComesAfterThePermissionEndedAsync()
    {
        await StartAsync(grantSeconds: 1);
        var grant = await GetPermissionAsync();
        await _guest.WaitForAsync<DockStatusSnapshot>(s => s.GrantId == grant && s.Status == DockConsentStatus.Expired, _deadline.Token);

        Assert.AreEqual(DockConsentStatus.Completed, (await DockAsync(_guest, grant)).Status);
    }

    [TestMethod]
    public async Task BothPlayersMayReportTheSameDockingAsync()
    {
        await StartAsync();
        var grant = await GetPermissionAsync();
        Assert.AreEqual(DockConsentStatus.Completed, (await DockAsync(_guest, grant)).Status);

        Assert.AreEqual(DockConsentStatus.Completed, (await DockAsync(_host, Guid.Empty)).Status);
    }

    [TestMethod]
    public async Task ACopyOfThePilotWithoutTheDockedVesselDoesNotRemoveItAsync()
    {
        await StartAsync();
        Assert.AreEqual(DockConsentStatus.Completed, (await DockAsync(_guest, await GetPermissionAsync())).Status);

        // The host's game had not heard of the docking when it sent this.
        _host.UploadVessel(_station, AgencyVesselOwnershipTest.FixtureVessel(_station, "Old", 1001));
        await _host.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == _station && s.Text.Contains("Docked") && s.Text.Contains("uid = 2001"), _deadline.Token);

        _guest.RequestVessels();
        var stored = await _guest.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == _station, _deadline.Token);
        StringAssert.Contains(stored.Text, "uid = 2001");
    }

    [TestMethod]
    [DataRow(true, DisplayName = "without a permission")]
    [DataRow(false, DisplayName = "failed in the game of the player")]
    public async Task ARefusedDockingGivesBothVesselsBackAsync(bool finished)
    {
        await StartAsync();
        var grant = finished ? Guid.NewGuid() : await GetPermissionAsync();

        var answer = await DockAsync(_guest, grant, finished);

        Assert.AreEqual(DockConsentStatus.Rejected, answer.Status);
        CollectionAssert.AreEquivalent(new[] { _station, _ship }, new[] { answer.SourceVesselId, answer.TargetVesselId });
        // They came before the answer, and each has only its own parts.
        var vessels = _guest.Unread.OfType<VesselProtoSnapshot>().ToDictionary(s => s.VesselId, s => s.Text);
        StringAssert.DoesNotMatch(vessels[_station], new global::System.Text.RegularExpressions.Regex("uid = 2001"));
        StringAssert.Contains(vessels[_ship], "uid = 2001");

        // The player is still there and can dock now.
        Assert.AreEqual(DockConsentStatus.Completed, (await DockAsync(_guest, finished ? await GetPermissionAsync() : grant)).Status);
    }
}
