using HeadlessTest.Infrastructure;
using LmpCommon.Message.Types;
using LmpCommon.Report;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Settings.Definition;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// A report of a problem: the server asks every game, adds its own part without secrets, and passes all of it on to the player who asked.
/// </summary>
[TestClass]
[DoNotParallelize]
public class ReportTest
{
    private const string AdminPassword = "xK9!pqz-secret", Webhook = "https://127.0.0.1:9/api/webhooks/123/abcDEF";

    public TestContext TestContext { get; set; }

    private readonly CancellationTokenSource _deadline = new(TimeSpan.FromMinutes(1));
    private readonly List<BotClient> _bots = new();

    [TestCleanup]
    public async Task CleanupAsync()
    {
        foreach (var bot in _bots) await bot.DisposeAsync();
        _deadline.Dispose();
    }

    private Task<ServerProcess> StartAsync(Action<GeneralSettingsDefinition> configure = null) => ServerProcess.StartAsync(TestContext, _deadline.Token, settings =>
    {
        settings.AdminPassword = AdminPassword;
        configure?.Invoke(settings);
    }, configure: server =>
    {
        server.WriteSettings("DiscordSettings.xml", new DiscordSettingsDefinition { WebhookUrl = Webhook });
        server.WriteSettings("WebsiteSettings.xml", new WebsiteSettingsDefinition { EnableWebsite = true, Port = server.WebPort });
    });

    private async Task<BotClient> JoinAsync(ServerProcess server, string name)
    {
        var bot = new BotClient(name, name.ToLowerInvariant() + "-" + Guid.NewGuid().ToString("N"));
        _bots.Add(bot);
        await bot.ConnectAsync(server.Port, _deadline.Token);
        return bot;
    }

    private Task<ReportRequestSnapshot> AskedAsync(BotClient bot) => bot.WaitForAsync<ReportRequestSnapshot>(_ => true, _deadline.Token);

    private static byte[] SomeBytes(int count, int seed)
    {
        var bytes = new byte[count];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    private static void SendPart(BotClient bot, int report, byte[] part)
    {
        var number = 0;
        foreach (var piece in ReportInbox.Split(part)) bot.SendReportPiece(report, number++, ReportInbox.PiecesOf(part), piece);
    }

    /// <summary>
    /// What the game of the player who asked does with the pieces
    /// </summary>
    private async Task<ReportInbox> CollectAsync(BotClient asker, ReportRequestSnapshot request)
    {
        var inbox = new ReportInbox(request.Players.Append(ReportInbox.Server), 0);
        var clock = Stopwatch.StartNew();
        while (!inbox.IsOver(clock.Elapsed.TotalSeconds))
        {
            var part = await asker.WaitForAsync<ReportPartSnapshot>(p => p.Id == request.Id, _deadline.Token);
            if (part.State == ReportPartState.Coming) Assert.IsTrue(inbox.Take(part.Owner, part.Number, part.Count, part.Piece, clock.Elapsed.TotalSeconds));
            else inbox.End(part.Owner, part.State);
        }

        return inbox;
    }

    private static Dictionary<string, string> Unpack(byte[] zip)
    {
        using var archive = new ZipArchive(new MemoryStream(zip));
        return archive.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var reader = new StreamReader(e.Open(), Encoding.UTF8);
            return reader.ReadToEnd();
        });
    }

    [TestMethod]
    public async Task EveryGameAndTheServerAddTheirPartWithoutSecretsAsync()
    {
        await using var server = await StartAsync();
        var (anna, bob, carl, dora) = (await JoinAsync(server, "Anna"), await JoinAsync(server, "Bob"), await JoinAsync(server, "Carl"), await JoinAsync(server, "Dora"));
        bob.SendChat("hello Anna", ChatChannel.Global, Guid.Empty);
        bob.SendChat("our own plan", ChatChannel.Agency, Guid.Empty);
        await server.TypeAsync($"/changesettings GeneralSettings AdminPassword {AdminPassword}", "Command input", _deadline.Token);

        anna.ReportProblem("The rocket is gone");
        var request = await AskedAsync(bob);
        Assert.AreEqual("Anna", request.AskedBy);
        Assert.AreEqual("Bob Carl Dora", string.Join(" ", request.Players.OrderBy(p => p)), "her own part does not go over the line");
        Assert.IsTrue(!request.LeaveOutChat && !request.StaysOnServer);
        Assert.IsTrue(Math.Abs(DateTime.UtcNow.Ticks - request.ServerTime) < TimeSpan.TicksPerSecond * 5);
        var part = SomeBytes(ReportRules.PieceBytes * 3 + 5, 1);
        SendPart(bob, request.Id, part);
        carl.SendReportPiece((await AskedAsync(carl)).Id, 0, 0, Array.Empty<byte>(), ReportPartState.Declined);
        dora.SendReportPiece((await AskedAsync(dora)).Id, 0, 0, Array.Empty<byte>(), ReportPartState.Failed);

        var inbox = await CollectAsync(anna, await AskedAsync(anna));
        CollectionAssert.AreEqual(part, inbox.PartOf("Bob"));
        Assert.AreEqual(ReportPartState.Declined, inbox.StateOf("Carl"));
        Assert.AreEqual(ReportPartState.Failed, inbox.StateOf("Dora"), "a game that cannot is not one that does not want to");

        var files = Unpack(inbox.PartOf(ReportInbox.Server));
        TestContext.WriteLine(files[ReportFile.About]);
        CollectionAssert.IsSubsetOf(new[] { ReportFile.About, "settings.txt", "server.log", "craft.log" }, files.Keys.ToArray());
        StringAssert.Contains(files[ReportFile.About], "  Bob: ping ");
        StringAssert.Contains(files["settings.txt"], "ServerName: Headless isolated test");
        StringAssert.Contains(files["settings.txt"], "AdminPassword: <hidden>");
        StringAssert.Contains(files["server.log"], "Client Bob (<id of Bob>) handshake successful");
        StringAssert.Contains(files["server.log"], "[Chat]: Bob: hello Anna");
        foreach (var (name, text) in files)
        foreach (var secret in new[] { AdminPassword, "abcDEF", "our own plan", anna.Identity, bob.Identity, carl.Identity })
            Assert.IsFalse(text.Contains(secret, StringComparison.OrdinalIgnoreCase), $"{name} contains {secret}");
    }

    /// <summary>
    /// The chat is in the log of the server, so it is not enough that Bob's own game leaves it out.
    /// </summary>
    [TestMethod]
    public async Task OnePlayerCanKeepTheChatOutOfReportsAsync()
    {
        await using var server = await StartAsync();
        var (anna, bob) = (await JoinAsync(server, "Anna"), await JoinAsync(server, "Bob"));
        bob.SendChat("our secret\n[10:00:00][Info]: is here", ChatChannel.Global, Guid.Empty);
        anna.SendChat("your secret", ChatChannel.Global, Guid.Empty);
        bob.LeaveChatOutOfReports();
        await bob.WaitForAsync<ChatSnapshot>(c => c.Text == "your secret", _deadline.Token);
        bob.ArmExpectedDisconnect(_ => true);
        await bob.DisposeAsync();
        _bots.Remove(bob);
        await anna.WaitForAsync<PlayerLeftSnapshot>(p => p.Player == "Bob", _deadline.Token);

        anna.ReportProblem("");
        var request = await AskedAsync(anna);
        Assert.IsTrue(request.LeaveOutChat, "also when he is gone");
        Assert.AreEqual(0, request.Players.Length);
        var log = Unpack((await CollectAsync(anna, request)).PartOf(ReportInbox.Server))["server.log"];
        StringAssert.Contains(log, "[Chat]: <left out>");
        Assert.IsFalse(log.Contains("our secret") || log.Contains("is here"), log);
    }

    [TestMethod]
    public async Task WhoLeavesOrSendsNonsenseDoesNotHoldItUpAndNobodyCanAskAgainAtOnceAsync()
    {
        await using var server = await StartAsync();
        var (anna, bob, eve) = (await JoinAsync(server, "Anna"), await JoinAsync(server, "Bob"), await JoinAsync(server, "Eve"));
        anna.ReportProblem("x");
        var request = await AskedAsync(anna);
        eve.ReportProblem("y");
        Assert.AreEqual(0, (await eve.WaitForAsync<ReportRefusedSnapshot>(_ => true, _deadline.Token)).Seconds, "nobody knows how long this one takes");

        bob.SendReportPiece(request.Id, 0, 3, SomeBytes(10, 1));
        eve.SendReportPiece(request.Id + 1, 0, 1, SomeBytes(10, 2));
        eve.SendReportPiece(request.Id, 0, 1 << 30, SomeBytes(10, 2));
        for (var i = 0; i < 2000; i++) eve.SendReportPiece(request.Id, i, 1 << 30, SomeBytes(ReportRules.PieceBytes, 2));
        await anna.WaitForAsync<ReportPartSnapshot>(p => p.Owner == "Bob" && p.Number == 0, _deadline.Token);
        bob.ArmExpectedDisconnect(_ => true);
        await bob.DisposeAsync();
        _bots.Remove(bob);
        await anna.WaitForAsync<ReportPartSnapshot>(p => p.Owner == "Bob" && p.State == ReportPartState.Gone, _deadline.Token);
        await Task.Delay(1000, _deadline.Token);
        Assert.IsFalse(anna.Unread.OfType<ReportPartSnapshot>().Any(p => p.Owner == "Eve"), "nothing that Eve sent fits");

        eve.ArmExpectedDisconnect(_ => true);
        await eve.DisposeAsync();
        _bots.Remove(eve);
        ReportRefusedSnapshot refused;
        do
        {
            await Task.Delay(500, _deadline.Token);
            anna.ReportProblem("z");
            refused = await anna.WaitForAsync<ReportRefusedSnapshot>(_ => true, _deadline.Token);
        } while (refused.Seconds == 0);
        Assert.IsTrue(refused.Seconds is > 30 and <= ReportRules.SecondsBetweenReports, refused.Seconds.ToString());
        server.ThrowIfExited();
    }

    /// <summary>
    /// With hidden craft the logs of the others would tell where these are.
    /// </summary>
    [TestMethod]
    public async Task WhereCraftAreHiddenThePartsStayOnTheServerAsync()
    {
        await using var server = await StartAsync(settings => settings.AgencyHideCraft = true);
        var (anna, bob) = (await JoinAsync(server, "Anna"), await JoinAsync(server, "Bob"));
        anna.ReportProblem("Where is\nmy rocket?");
        var request = await AskedAsync(anna);
        Assert.IsTrue(request.StaysOnServer);
        Assert.AreEqual("Anna Bob", string.Join(" ", request.Players.OrderBy(p => p)));
        var parts = new[] { SomeBytes(5000, 1), SomeBytes(9000, 2) };
        SendPart(anna, request.Id, parts[0]);
        SendPart(bob, (await AskedAsync(bob)).Id, parts[1]);

        var stored = await anna.WaitForAsync<ReportStoredSnapshot>(s => s.Id == request.Id, _deadline.Token);
        Assert.IsFalse(anna.Unread.OfType<ReportPartSnapshot>().Any());
        using var zip = ZipFile.OpenRead(Path.Combine(server.Root, "Reports", stored.File));
        CollectionAssert.AreEquivalent(new[] { ReportFile.Cover, "server.zip", "game Anna.zip", "game Bob.zip" }, zip.Entries.Select(e => e.FullName).ToArray());
        using var content = new MemoryStream();
        using (var bobs = zip.GetEntry("game Bob.zip").Open()) await bobs.CopyToAsync(content);
        CollectionAssert.AreEqual(parts[1], content.ToArray());
        using var cover = new StreamReader(zip.GetEntry(ReportFile.Cover).Open());
        StringAssert.Contains(await cover.ReadToEndAsync(), "asked by: Anna\r\nwhat went wrong: Where is my rocket?\r\n");
    }

    /// <summary>
    /// A player wrote lines of 60 KB into the chat, and the server took minutes for each. And the disk of the server is full, or a virus scanner is there.
    /// </summary>
    [TestMethod]
    public async Task NeitherLongChatNorAFolderThatCannotBeWrittenStopsTheServerAsync()
    {
        await using var server = await StartAsync(settings => settings.AgencyHideCraft = true);
        var eve = await JoinAsync(server, "Eve");
        foreach (var again in new[] { "password", "a@", "http://", "eyJ" }) eve.SendChat(string.Concat(Enumerable.Repeat(again, 60000 / again.Length)), ChatChannel.Global, Guid.Empty);
        for (var i = 0; i < 4; i++) Assert.IsTrue((await eve.WaitForAsync<ChatSnapshot>(_ => true, _deadline.Token)).Text.Length <= 500);
        var reports = Path.Combine(server.Root, "Reports");
        await File.WriteAllTextAsync(reports, "a file where the folder should be", _deadline.Token);

        var clock = Stopwatch.StartNew();
        eve.ReportProblem("x");
        var request = await AskedAsync(eve);
        SendPart(eve, request.Id, SomeBytes(100, 1));
        Assert.AreEqual("", (await eve.WaitForAsync<ReportStoredSnapshot>(s => s.Id == request.Id, _deadline.Token)).File, "the player must not look for a file that is not there");
        Assert.IsTrue(clock.Elapsed < TimeSpan.FromSeconds(10), clock.Elapsed.ToString());
        await server.WaitForLogAsync("could not be written", _deadline.Token);
    }

    [TestMethod]
    public async Task TheHostAsksInTheConsoleOrOnTheWebsiteAsync()
    {
        await using var server = await StartAsync();
        var reports = Directory.CreateDirectory(Path.Combine(server.Root, "Reports")).FullName;
        for (var i = 1; i <= 12; i++) await File.WriteAllTextAsync(Path.Combine(reports, $"report 2026-01-{i:00} 10.00.00.zip"), "old");
        var bob = await JoinAsync(server, "Bob");
        await server.TypeAsync("/report all is slow", "Report 1", _deadline.Token);
        var request = await AskedAsync(bob);
        Assert.AreEqual("", request.AskedBy);
        SendPart(bob, request.Id, SomeBytes(100, 1));
        await server.WaitForLogAsync("Report 1 is ready", _deadline.Token);
        var files = Directory.GetFiles(reports).Select(Path.GetFileName).OrderBy(f => f, StringComparer.Ordinal).ToArray();
        Assert.AreEqual(ReportRules.FilesOnServer, files.Length);
        Assert.AreEqual("report 2026-01-04 10.00.00.zip", files[0]);

        using var browser = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{server.WebPort}") };
        Task<HttpResponseMessage> PostAsync(string action, string body) => browser.PostAsync("/api/" + action, new StringContent(body, Encoding.UTF8, "application/json"));
        (await PostAsync("login", $"{{\"password\":\"{AdminPassword}\"}}")).EnsureSuccessStatusCode();
        var answer = await (await PostAsync("report", "{}")).EnsureSuccessStatusCode().Content.ReadAsStringAsync();
        StringAssert.Contains(answer, "Reports");
        Assert.AreEqual(2, (await AskedAsync(bob)).Id, "the host does not have to wait for a minute");
        Assert.IsFalse((await PostAsync("report", "{}")).IsSuccessStatusCode, "one at a time");
        bob.SendReportPiece(2, 0, 0, Array.Empty<byte>(), ReportPartState.Declined);
        await server.WaitForLogAsync("Report 2 is ready", _deadline.Token);
    }
}
