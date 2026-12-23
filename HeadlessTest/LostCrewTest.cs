using HeadlessTest.Infrastructure;
using LmpCommon.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// The crew of a vessel comes home when an admin removes the vessel, or when a game ends before the server got the vessel. Everybody
/// must hear it, and nothing may happen to a crew whose vessel exists.
/// </summary>
[TestClass]
[DoNotParallelize]
public class LostCrewTest
{
    public TestContext TestContext { get; set; }

    [TestMethod]
    public async Task TheCrewOfAVesselThatIsGoneIsAvailableAgainAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var pilot = new BotClient("Pilot", "pilot-" + Guid.NewGuid().ToString("N"));
        await using var other = new BotClient("Other", "other-" + Guid.NewGuid().ToString("N"));
        await pilot.ConnectAsync(server.Port, token);
        await other.ConnectAsync(server.Port, token);

        var craft = Guid.NewGuid();
        foreach (var name in new[] { "Aboard Kerman", "Launching Kerman" })
        {
            pilot.SendKerbal(name, $"name = {name}\ntype = Crew\ntrait = Pilot\nstate = Assigned\n");
            pilot.AcquireKerbal(name);
            await other.WaitForAsync<KerbalLockSnapshot>(s => s.Kerbal == name, token);
        }
        pilot.UploadVessel(craft, AgencyVesselOwnershipTest.FixtureVessel(craft, "Craft", 1001)
            .Replace("type = Ship", "type = Ship\nsplashed = False").Replace("parent = 0", "parent = 0\ncrew = Aboard Kerman"));
        await other.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == craft, token);

        await pilot.DisconnectForReconnectAsync(token);
        await other.WaitForAsync<KerbalProtoSnapshot>(s => IsHome(s, "Launching Kerman"), token);
        Assert.IsFalse(other.KerbalProtos.Any(s => IsHome(s, "Aboard Kerman")), "The vessel is still there");

        await server.SendCommandAsync("/clearvessels * * * *", token);
        await other.WaitForAsync<KerbalProtoSnapshot>(s => IsHome(s, "Aboard Kerman"), token);
        server.ThrowIfExited();
    }

    private static bool IsHome(KerbalProtoSnapshot change, string name) => change.Kerbal.Name == name && change.Kerbal.ConfigNodeText.Contains("state = Available");
}
