using HeadlessTest.Infrastructure;
using LmpCommon.Markers;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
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

    private static string Texts(MarkersSnapshot snapshot) => string.Join(", ", snapshot.Markers.Select(m => $"{m.Text} by {m.Player}"));

    private static SharedMarker Marker(string text, Guid agency = default) => new() { Id = Guid.NewGuid(), Text = text, Body = "Kerbin", AgencyId = agency };

    private static BotClient Bot(string name) => new(name, name + Guid.NewGuid().ToString("N"));
}
