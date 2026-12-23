using HeadlessTest.Infrastructure;
using LmpCommon.Markers;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// The markers are the same for all players who may see them, and the server keeps them.
/// </summary>
[TestClass]
[DoNotParallelize]
public class MarkersTest
{
    public TestContext TestContext { get; set; }

    [TestMethod]
    public async Task MarkersReachThoseWhoMaySeeThemAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token);
        await using var ann = Bot("Ann");
        await using var bob = Bot("Bob");
        await ann.ConnectAsync(server.Port, token);
        await bob.ConnectAsync(server.Port, token);

        var open = Marker("Land here");
        var secret = Marker("Secret base", Guid.NewGuid());
        ann.SetMarker(open);
        ann.SetMarker(secret);
        await ann.WaitForAsync<MarkersSnapshot>(s => Texts(s) == "Land here by Ann, Secret base by Ann", token);
        await bob.WaitForAsync<MarkersSnapshot>(s => Texts(s) == "Land here by Ann", token);

        open.Text = "Land there";
        bob.SetMarker(open);
        await ann.WaitForAsync<MarkersSnapshot>(s => Texts(s) == "Land there by Ann, Secret base by Ann", token);
        bob.RemoveMarker(secret.Id);

        await using var late = Bot("Late");
        await late.ConnectAsync(server.Port, token);
        late.RequestMarkers();
        await late.WaitForAsync<MarkersSnapshot>(s => Texts(s) == "Land there by Ann", token);

        late.RemoveMarker(open.Id);
        await ann.WaitForAsync<MarkersSnapshot>(s => Texts(s) == "Secret base by Ann", token);
        await bob.WaitForAsync<MarkersSnapshot>(s => Texts(s) == "", token);
        bob.SetMarker(new SharedMarker { Id = open.Id, Text = "Too late" });
        await bob.WaitForAsync<MarkerRefusedSnapshot>(s => s.Reason == MarkerRefusal.Gone, token);
    }

    /// <summary>
    /// The server handles all messages in one line, so a player who floods it must not make the others wait.
    /// </summary>
    [TestMethod]
    public async Task AFloodOfChangesHoldsUpNobodyAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token);
        await using var ann = Bot("Ann");
        await using var bob = Bot("Bob");
        await ann.ConnectAsync(server.Port, token);
        await bob.ConnectAsync(server.Port, token);

        var marker = Marker("0");
        var clock = Stopwatch.StartNew();
        for (var i = 1; i <= 2000; i++)
        {
            marker.Text = i.ToString();
            ann.SetMarker(marker);
        }
        await ann.WaitForAsync<MarkerRefusedSnapshot>(s => s.Reason == MarkerRefusal.TooFast, token);
        var vessel = Guid.NewGuid();
        bob.UploadVessel(vessel, AgencyVesselOwnershipTest.FixtureVessel(vessel, "Ship", 1001));
        await ann.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == vessel, token);
        await Task.Delay(1500, token);

        var lists = bob.Unread.OfType<MarkersSnapshot>().ToArray();
        TestContext.WriteLine($"{clock.Elapsed.TotalSeconds:0.0} s, {lists.Length} lists");
        Assert.IsTrue(lists.Length > 0 && lists.Length <= clock.Elapsed.TotalSeconds + 2, $"{lists.Length} lists in {clock.Elapsed}");
        Assert.IsTrue(int.Parse(lists.Last().Markers.Single().Text) < 100, "most changes should be dropped");
        Assert.IsTrue(ann.Unread.OfType<MarkerRefusedSnapshot>().Count() < 100, "the answers are a flood themselves");
    }

    private static string Texts(MarkersSnapshot snapshot) => string.Join(", ", snapshot.Markers.Select(m => $"{m.Text} by {m.Player}"));

    private static SharedMarker Marker(string text, Guid agency = default) => new() { Id = Guid.NewGuid(), Text = text, Body = "Kerbin", AgencyId = agency };

    private static BotClient Bot(string name) => new(name, name + Guid.NewGuid().ToString("N"));
}
