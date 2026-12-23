using HeadlessTest.Infrastructure;
using LmpCommon.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using Server.Settings.Definition;
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// The server writes down what the messages of the players show, tells Discord, and does not wait for it.
/// </summary>
[TestClass]
[DoNotParallelize]
public class MissionLogTest
{
    private const string Secret = "do-not-log-this";

    public TestContext TestContext { get; set; }

    [TestMethod]
    public async Task AFlightOfTwoPlayersIsInTheLogAndOnDiscordAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        var discord = new HttpListener();
        var told = new ConcurrentQueue<string>();
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox, configure: s =>
        {
            discord.Prefixes.Add($"http://127.0.0.1:{s.WebPort}/");
            discord.Start();
            s.WriteSettings("DiscordSettings.xml", new DiscordSettingsDefinition { WebhookUrl = $"http://127.0.0.1:{s.WebPort}/api/webhooks/1/{Secret}", SecondsUntilLeft = 1 });
        });
        using var _ = discord;
        var answering = true;
        var listening = Task.Run(async () =>
        {
            while (true)
            {
                var context = await discord.GetContextAsync();
                using (var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8))
                    foreach (var line in ((string)JObject.Parse(await reader.ReadToEndAsync())["content"]).Split('\n')) told.Enqueue(line);
                if (!Volatile.Read(ref answering)) continue;
                context.Response.StatusCode = 204;
                context.Response.Close();
            }
        });
        async Task ToldAsync(string line)
        {
            while (!told.Contains(line)) await Task.Delay(50, token);
        }

        await using var anna = new BotClient("Anna", "anna-" + Guid.NewGuid().ToString("N"));
        await using var bob = new BotClient("Bob", "bob-" + Guid.NewGuid().ToString("N"));
        await anna.ConnectAsync(server.Port, token);
        await bob.ConnectAsync(server.Port, token);
        await ToldAsync("Bob is online. Online now: Anna, Bob.");

        Guid station = Guid.NewGuid(), ship = Guid.NewGuid();
        anna.UploadVessel(ship, AgencyVesselOwnershipTest.FixtureVessel(ship, "*Ship*", 1001));
        bob.UploadVessel(station, AgencyVesselOwnershipTest.FixtureVessel(station, "Station", 2001));
        await anna.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == station, token);
        await bob.WaitForAsync<VesselProtoSnapshot>(s => s.VesselId == ship, token);
        anna.AcquireControl(ship);
        bob.AcquireControl(station);
        anna.SendSituation(ship, "*Ship*", "PRELAUNCH", "Kerbin");
        anna.SendSituation(ship, "*Ship*", "FLYING", "Kerbin");
        anna.SendPosition(ship, "Kerbin", 75000, 100);
        bob.SendPosition(ship, "Kerbin", 260000, 100);
        anna.SendSituation(ship, "*Ship*", "ORBITING", "Mun");
        anna.SendSituation(ship, "*Ship*", "LANDED", "Mun");
        await ToldAsync(@"Record: Anna is 70 km above Kerbin with \*Ship\*");
        await ToldAsync(@"Anna landed \*Ship\* on Mun, the first landing there");
        anna.CompleteDock(Guid.Empty, Guid.Empty, station, 2001, ship, 1001, "");
        // Whose message comes first is named first. Bob's game saw the same docking.
        await bob.WaitForAsync<VesselCoupleSnapshot>(c => c.CoupledVesselId == ship, token);
        bob.CompleteDock(Guid.Empty, Guid.Empty, station, 2001, ship, 1001, "");
        await ToldAsync(@"Anna and Bob docked \*Ship\* to Station");
        Assert.IsFalse(told.Any(line => line.Contains("launched") || line.Contains("250 km")), string.Join("\n", told));

        Volatile.Write(ref answering, false);
        await bob.DisconnectForReconnectAsync(token);
        await ToldAsync("Bob left. Online now: Anna.");
        anna.ArmExpectedDisconnect(reason => reason.Contains("shutting down", StringComparison.Ordinal));
        Assert.AreEqual(0, await server.StopWithSignalAsync("TERM", token), "the server waits for a Discord that does not answer");
        Assert.IsFalse(server.LogTail.Contains(Secret));

        var log = JObject.Parse(File.ReadAllText(Path.Combine(server.Root, "Universe", "MissionLog.json")));
        CollectionAssert.AreEqual(new[] { "Launch", "Height", "Landing", "Docking" },
            log["Entries"].Select(e => ((LmpCommon.Logbook.MissionLogKind)(int)e["Kind"]).ToString()).ToArray());
    }

    /// <summary>
    /// When a server restarts with a crew in orbit, every game that joins first reports that crew as missing and then as assigned.
    /// </summary>
    [TestMethod]
    public async Task AKerbalWhoStaysDeadIsWrittenDownOnceAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var anna = new BotClient("Anna", "anna-" + Guid.NewGuid().ToString("N"));
        await anna.ConnectAsync(server.Port, token);
        anna.RequestKerbals();
        var crew = (await anna.WaitForAsync<KerbalRosterSnapshot>(_ => true, token)).Kerbals.ToDictionary(k => k.Name, k => k.ConfigNodeText);
        foreach (var (name, states) in new[] { ("Bill Kerman", "Assigned Missing Assigned"), ("Jebediah Kerman", "Assigned Dead Missing") })
        foreach (var state in states.Split(' '))
            anna.SendKerbal(name, global::System.Text.RegularExpressions.Regex.Replace(crew[name], @"state = \w+", "state = " + state));
        await server.WaitForLogAsync("Mission log: Anna lost Jebediah Kerman", token);
        await Task.Delay(1000, token);
        await server.SendCommandAsync("/backup now", token);
        await server.WaitForLogAsync("Manual backup completed", token);
        Assert.AreEqual(1, JObject.Parse(File.ReadAllText(Path.Combine(server.Root, "Universe", "MissionLog.json")))["Entries"].Count());
    }
}
