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
        pilot.UploadVessel(craft, Craft(craft, "Aboard Kerman"));
        await other.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == craft, token);

        await pilot.DisconnectForReconnectAsync(token);
        await other.WaitForAsync<KerbalProtoSnapshot>(s => IsHome(s, "Launching Kerman"), token);
        Assert.IsFalse(other.KerbalProtos.Any(s => IsHome(s, "Aboard Kerman")), "The vessel is still there");

        // Who is near a craft has the locks of its crew. Who flies a craft keeps it when an admin removes it.
        var flown = Guid.NewGuid();
        other.SendKerbal("Flying Kerman", "name = Flying Kerman\ntype = Crew\ntrait = Pilot\nstate = Assigned\n");
        other.UploadVessel(flown, Craft(flown, "Flying Kerman"));
        other.AcquireControl(flown);
        other.AcquireKerbal("Flying Kerman");
        other.AcquireKerbal("Aboard Kerman");
        await other.WaitForAsync<KerbalLockSnapshot>(s => s.Kerbal == "Aboard Kerman", token);
        do // the server stores a vessel a moment after it received it
        {
            other.RequestVessels();
            await Task.Delay(100, token);
        } while (!other.Unread.OfType<VesselProtoSnapshot>().Any(s => s.VesselId == flown));
        await server.SendCommandAsync("/clearvessels * * * *", token);
        await other.WaitForAsync<KerbalProtoSnapshot>(s => IsHome(s, "Aboard Kerman"), token);
        await other.WaitForAsync<VesselRemoveSnapshot>(s => s.VesselId == flown, token);
        Assert.IsFalse(other.KerbalProtos.Any(s => IsHome(s, "Flying Kerman")));
        server.ThrowIfExited();
    }

    /// <summary>
    /// A kerbal of one agency sits in a craft of another one, which recovers the craft. Only the game of the other agency knows what
    /// happened, and its two messages can arrive in either order.
    /// </summary>
    [TestMethod]
    public async Task TheOwnerHearsWhatHappenedInTheCraftOfAnotherAgencyAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.AgencyKerbalsPerAgency = true);
        await using var owner = new BotClient("Owner", "owner-" + Guid.NewGuid().ToString("N"));
        await using var host = new BotClient("Host", "host-" + Guid.NewGuid().ToString("N"));
        await owner.ConnectAsync(server.Port, token);
        await host.ConnectAsync(server.Port, token);

        foreach (var kerbalFirst in new[] { true, false })
        {
            var guest = kerbalFirst ? "First Kerman" : "Second Kerman";
            var craft = Guid.NewGuid();
            owner.SendKerbal(guest, $"name = {guest}\ntype = Crew\ntrait = Pilot\nstate = Assigned\n");
            await host.WaitForAsync<KerbalProtoSnapshot>(s => s.Kerbal.Name == guest && s.Kerbal.Foreign, token);
            host.UploadVessel(craft, Craft(craft, guest));
            await owner.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == craft, token);

            if (!kerbalFirst) host.RemoveVessel(craft);
            foreach (var state in new[] { "Available", "Missing" })
                host.SendKerbal(guest, $"name = {guest}\ntype = Unowned\ntrait = Pilot\nstate = {state}\n");
            if (kerbalFirst)
            {
                await Task.Delay(2500, token);
                Assert.IsFalse(owner.KerbalProtos.Any(s => s.Kerbal.Name == guest), "A client is wrong about a kerbal whose craft is still there");
                host.RemoveVessel(craft);
            }
            var lost = await owner.WaitForAsync<KerbalProtoSnapshot>(s => s.Kerbal.Name == guest, token);
            StringAssert.Contains(lost.Kerbal.ConfigNodeText, "state = Missing", "KSP reports both when a craft is terminated");
            Assert.IsFalse(lost.Kerbal.Foreign);
        }
        server.ThrowIfExited();
    }

    private static string Craft(Guid id, string crew) => AgencyVesselOwnershipTest.FixtureVessel(id, "Craft", (uint)id.GetHashCode() | 1)
        .Replace("type = Ship", "type = Ship\nsplashed = False").Replace("parent = 0", $"parent = 0\ncrew = {crew}");

    private static bool IsHome(KerbalProtoSnapshot change, string name) => change.Kerbal.Name == name && change.Kerbal.ConfigNodeText.Contains("state = Available");
}
