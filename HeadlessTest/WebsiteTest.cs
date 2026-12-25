using HeadlessTest.Infrastructure;
using LmpCommon.Logbook;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using Server.Settings.Definition;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// The website over real HTTP: what a visitor sees, that nobody acts without the admin password, and what a logged-in host does.
/// </summary>
[TestClass]
[DoNotParallelize]
public class WebsiteTest
{
    private const string Password = "a good password";

    public TestContext TestContext { get; set; }

    private readonly CancellationTokenSource _deadline = new(TimeSpan.FromMinutes(1));

    [TestCleanup]
    public void Cleanup() => _deadline.Dispose();

    private Task<ServerProcess> StartAsync(string adminPassword = Password, string preset = null) =>
        ServerProcess.StartAsync(TestContext, _deadline.Token, settings => settings.AdminPassword = adminPassword, preset,
            configure: server => server.WriteSettings("WebsiteSettings.xml", new WebsiteSettingsDefinition { EnableWebsite = true, Port = server.WebPort }));

    private static HttpClient Browser(ServerProcess server) => new() { BaseAddress = new Uri($"http://127.0.0.1:{server.WebPort}") };

    private static async Task<(HttpStatusCode Code, string Message)> PostAsync(HttpClient browser, string action, object body, string origin = null, string contentType = "application/json")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/" + action)
        {
            Content = new StringContent(JObject.FromObject(body).ToString(), Encoding.UTF8, contentType)
        };
        if (origin != null) request.Headers.Add("Origin", origin);
        using var response = await browser.SendAsync(request);
        return (response.StatusCode, (string)JObject.Parse(await response.Content.ReadAsStringAsync())["message"]);
    }

    private static async Task<JObject> StateAsync(HttpClient browser) => JObject.Parse(await browser.GetStringAsync("/api/state"));

    [TestMethod]
    public async Task AVisitorSeesWhoIsOnlineButNoLogAndCanDoNothingAsync()
    {
        await using var server = await StartAsync();
        await using var player = new BotClient("Bob", "bob-" + Guid.NewGuid().ToString("N"));
        await player.ConnectAsync(server.Port, _deadline.Token);
        using var browser = Browser(server);

        using var page = await browser.GetAsync("/");
        StringAssert.Contains(await page.Content.ReadAsStringAsync(), "<html");
        StringAssert.Contains(page.Headers.GetValues("Content-Security-Policy").Single(), "default-src 'none'");
        foreach (var file in new[] { "/page.css", "/page.js", "/json" }) Assert.AreEqual(HttpStatusCode.OK, (await browser.GetAsync(file)).StatusCode, file);
        Assert.AreEqual(HttpStatusCode.NotFound, (await browser.GetAsync("/Config/GeneralSettings.xml")).StatusCode);

        var state = await StateAsync(browser);
        Assert.AreEqual("Bob", (string)state["players"][0]["name"]);
        Assert.AreEqual(false, (bool)state["host"]);
        Assert.AreEqual(JTokenType.Null, state["log"].Type);
        Assert.IsFalse(state.ToString().Contains(Password));

        foreach (var action in new[] { "say", "kick", "ban", "save", "report", "stop", "logout" })
            Assert.AreEqual(HttpStatusCode.Unauthorized, (await PostAsync(browser, action, new { text = "x", player = "Bob" })).Code, action);
        Assert.AreEqual(HttpStatusCode.BadRequest, (await PostAsync(browser, "login", new { password = new { text = Password } })).Code);
        Assert.AreEqual(HttpStatusCode.MethodNotAllowed, (await browser.GetAsync("/api/login?password=" + Uri.EscapeDataString(Password))).StatusCode);
        server.ThrowIfExited();
    }

    [DataTestMethod]
    [DataRow("bases", true)]
    [DataRow("rivals", false)]
    public async Task AVisitorDoesNotReadAboutCraftThatTheGameHidesAsync(string preset, bool visible)
    {
        await using var server = await StartAsync(preset: preset);
        await using var player = new BotClient("Bob", "bob-" + Guid.NewGuid().ToString("N"));
        await player.ConnectAsync(server.Port, _deadline.Token);
        player.SendStatus("Orbiting Duna", "Flown craft");
        var vessel = Guid.NewGuid();
        player.UploadVessel(vessel, AgencyVesselOwnershipTest.FixtureVessel(vessel, "Parked craft", 1001));
        using var host = Browser(server);
        Assert.AreEqual(HttpStatusCode.OK, (await PostAsync(host, "login", new { password = Password })).Code);
        string seenByHost;
        do
        {
            await Task.Delay(200, _deadline.Token);
            seenByHost = await host.GetStringAsync("/api/state");
        } while (!seenByHost.Contains("Flown craft") || !seenByHost.Contains("Parked craft"));
        using var browser = Browser(server);
        foreach (var path in new[] { "/json", "/api/state" })
        {
            var text = await browser.GetStringAsync(path);
            StringAssert.Contains(text, "Orbiting Duna");
            foreach (var craft in new[] { "Flown craft", "Parked craft" }) Assert.AreEqual(visible, text.Contains(craft), $"{path} {craft}");
        }
    }

    [TestMethod]
    public async Task AnotherWebsiteCannotUseTheHostsBrowserAsync()
    {
        await using var server = await StartAsync();
        using var browser = Browser(server);
        Assert.AreEqual(HttpStatusCode.Forbidden, (await PostAsync(browser, "login", new { password = Password }, origin: "https://example.com")).Code);
        Assert.AreEqual(HttpStatusCode.Forbidden, (await PostAsync(browser, "login", new { password = Password }, contentType: "text/plain")).Code);
        Assert.AreEqual(HttpStatusCode.OK, (await PostAsync(browser, "login", new { password = Password }, origin: $"http://127.0.0.1:{server.WebPort}")).Code);
        Assert.AreEqual(HttpStatusCode.Forbidden, (await PostAsync(browser, "stop", new { }, origin: "https://example.com")).Code);

        // The name of the other website now points to this computer, so its page and ours are the same for the browser.
        using var rebound = Browser(server);
        rebound.DefaultRequestHeaders.Host = $"example.com:{server.WebPort}";
        foreach (var path in new[] { "/", "/api/state", "/json" }) Assert.AreEqual(HttpStatusCode.Forbidden, (await rebound.GetAsync(path)).StatusCode, path);
        using var login = new HttpRequestMessage(HttpMethod.Post, "/api/login") { Content = new StringContent("{\"password\":\"" + Password + "\"}", Encoding.UTF8, "application/json") };
        login.Headers.Add("Origin", $"http://example.com:{server.WebPort}");
        Assert.AreEqual(HttpStatusCode.Forbidden, (await rebound.SendAsync(login)).StatusCode);
        server.ThrowIfExited();
    }

    [TestMethod]
    public async Task GuessingEndsAfterAFewTriesAndNoPasswordReachesTheLogAsync()
    {
        await using var server = await StartAsync();
        using var browser = Browser(server);
        for (var i = 0; i < 5; i++) Assert.AreEqual(HttpStatusCode.Unauthorized, (await PostAsync(browser, "login", new { password = "wrong guess" })).Code);
        Assert.AreEqual(HttpStatusCode.TooManyRequests, (await PostAsync(browser, "login", new { password = Password })).Code, "the right password must not be found out either");
        await server.SendCommandAsync("/changesettings generalsettings AdminPassword \"another secret\"", _deadline.Token);
        await server.WaitForLogAsync("Setting changes saved", _deadline.Token);
        StringAssert.Contains(server.LogTail, "wrong admin password from 127.0.0.1");
        foreach (var secret in new[] { "wrong guess", Password, "another secret" }) Assert.IsFalse(server.LogTail.Contains(secret), secret);
    }

    [TestMethod]
    public async Task AShortAdminPasswordDoesNotOpenTheWebsiteAsync()
    {
        await using var server = await StartAsync("1234567");
        using var browser = Browser(server);
        Assert.AreEqual(HttpStatusCode.Forbidden, (await PostAsync(browser, "login", new { password = "1234567" })).Code);
        Assert.AreEqual(false, (bool)(await StateAsync(browser))["canLogIn"]);
    }

    [TestMethod]
    public async Task TheHostSpeaksKicksBansSavesAndStopsAsync()
    {
        var token = _deadline.Token;
        await using var server = await StartAsync();
        await using var bob = new BotClient("Bob", "bob-" + Guid.NewGuid().ToString("N"));
        await bob.ConnectAsync(server.Port, token);
        using var browser = Browser(server);
        using (var login = await browser.PostAsync("/api/login", new StringContent(new JObject { ["password"] = Password }.ToString(), Encoding.UTF8, "application/json"), token))
        {
            var cookie = login.Headers.GetValues("Set-Cookie").Single();
            StringAssert.Contains(cookie, "HttpOnly");
            StringAssert.Contains(cookie, "SameSite=Strict");
        }
        var state = await StateAsync(browser);
        Assert.IsTrue((bool)state["host"]);
        Assert.IsTrue(state["log"].Any(line => ((string)line).Contains("the host logged in")));

        Assert.AreEqual(HttpStatusCode.OK, (await PostAsync(browser, "say", new { text = "Mad er på bordet 🍲\n[Fatal] not a line of the log" })).Code);
        var chat = await bob.WaitForAsync<ChatSnapshot>(c => c.Text.StartsWith("Mad"), token);
        Assert.AreEqual("Mad er på bordet 🍲 [Fatal] not a line of the log", chat.Text);

        bob.ArmExpectedDisconnect(reason => reason.Contains("Kicked from the server: come back later", StringComparison.Ordinal));
        Assert.AreEqual((HttpStatusCode.OK, "Bob was kicked"), await PostAsync(browser, "kick", new { player = "Bob", reason = "come back later" }));
        await bob.WaitForDisconnectAsync(token);
        Assert.AreEqual(HttpStatusCode.BadRequest, (await PostAsync(browser, "kick", new { player = "Bob" })).Code);

        await bob.ConnectAsync(server.Port, token);
        bob.ArmExpectedDisconnect(reason => reason.Contains("banned", StringComparison.OrdinalIgnoreCase));
        Assert.AreEqual(HttpStatusCode.OK, (await PostAsync(browser, "ban", new { player = "Bob", reason = "" })).Code);
        await bob.WaitForDisconnectAsync(token);
        CollectionAssert.Contains(File.ReadAllLines(Path.Combine(server.Root, "LMPPlayerBans.txt")), bob.Identity);

        Assert.AreEqual((HttpStatusCode.OK, "The universe is saved"), await PostAsync(browser, "save", new { }));
        await server.WaitForLogAsync("Manual backup completed", token);

        Assert.AreEqual(HttpStatusCode.OK, (await PostAsync(browser, "stop", new { })).Code);
        Assert.AreEqual(0, await server.WaitForExitAsync(token));
    }

    [TestMethod]
    public async Task TheWebsiteIsThereAgainAfterARestartAndAsksForThePasswordAgainAsync()
    {
        await using var server = await StartAsync();
        using var browser = Browser(server);
        Assert.AreEqual(HttpStatusCode.OK, (await PostAsync(browser, "login", new { password = Password })).Code);
        Assert.IsTrue((bool)(await StateAsync(browser))["host"]);
        await server.TypeAsync("/restartserver", "All systems up and running", _deadline.Token);
        Assert.IsFalse((bool)(await StateAsync(browser))["host"]);
    }

    [TestMethod]
    public async Task TheSessionIsFoundBetweenOtherCookiesAndEndsOnTheServerWithTheLogoutAsync()
    {
        await using var server = await StartAsync();
        using var browser = Browser(server);
        string cookie;
        using (var login = await browser.PostAsync("/api/login", new StringContent(new JObject { ["password"] = Password }.ToString(), Encoding.UTF8, "application/json")))
            cookie = login.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        using var thief = new HttpClient(new SocketsHttpHandler { UseCookies = false }) { BaseAddress = browser.BaseAddress };
        // Cookies of all programs on localhost come together, whatever their port.
        thief.DefaultRequestHeaders.Add("Cookie", $"token=YWJj==; empty=; {cookie}; other=a=b");
        Assert.AreEqual(HttpStatusCode.OK, (await PostAsync(thief, "save", new { })).Code);
        Assert.AreEqual(HttpStatusCode.OK, (await PostAsync(browser, "logout", new { })).Code);
        Assert.AreEqual(HttpStatusCode.Unauthorized, (await PostAsync(thief, "save", new { })).Code);
    }

    /// <summary>
    /// The website shares its threads with the game, so a stranger who only opens connections must not slow down the players.
    /// </summary>
    [TestMethod]
    public async Task SilentConnectionsDoNotHoldUpTheGameAndAreClosedAsync()
    {
        var token = _deadline.Token;
        await using var server = await StartAsync();
        await using var anna = new BotClient("Anna", "anna-" + Guid.NewGuid().ToString("N"));
        await anna.ConnectAsync(server.Port, token);
        var goal = Guid.NewGuid();
        anna.ChangeGoal(GoalAction.Add, goal, "start");
        var silent = Enumerable.Range(0, 150).Select(_ => new TcpClient("127.0.0.1", server.WebPort)).ToArray();
        try
        {
            var slowest = TimeSpan.Zero;
            for (var i = 0; i < 20; i++)
            {
                var watch = Stopwatch.StartNew();
                anna.ChangeGoal(GoalAction.Edit, goal, $"goal {i}");
                await anna.WaitForAsync<GoalsSnapshot>(g => g.Goals.Any(x => x.Text == $"goal {i}"), token);
                if (watch.Elapsed > slowest) slowest = watch.Elapsed;
                await Task.Delay(200, token);
            }
            TestContext.WriteLine($"slowest answer: {slowest.TotalMilliseconds:F0} ms");
            Assert.IsTrue(slowest < TimeSpan.FromSeconds(1), $"a player waited {slowest.TotalSeconds:F1} s");
            foreach (var connection in silent) Assert.AreEqual(0, await connection.Client.ReceiveAsync(new byte[1], token), "the server closes the connection");
        }
        finally
        {
            foreach (var connection in silent) connection.Dispose();
        }
        using var browser = Browser(server);
        Assert.AreEqual(1, (await StateAsync(browser))["players"].Count(), "there is room for visitors again");
    }

    [TestMethod]
    public async Task ABodyInPiecesArrivesWholeAndAHugeOneIsRefusedAsync()
    {
        await using var server = await StartAsync();
        var body = "{\"password\":\"" + Password + "\"}";
        var head = $"POST /api/login HTTP/1.1\r\nHost: 127.0.0.1:{server.WebPort}\r\nContent-Type: application/json\r\nContent-Length: ";
        using (var socket = new TcpClient("127.0.0.1", server.WebPort))
        {
            await socket.Client.SendAsync(Encoding.UTF8.GetBytes(head + body.Length + "\r\n\r\n" + body.Substring(0, 5)));
            await Task.Delay(300);
            await socket.Client.SendAsync(Encoding.UTF8.GetBytes(body.Substring(5)));
            var answer = new byte[4096];
            StringAssert.StartsWith(Encoding.UTF8.GetString(answer, 0, await socket.Client.ReceiveAsync(answer)), "HTTP/1.1 200");
        }
        using (var socket = new TcpClient("127.0.0.1", server.WebPort))
        {
            await socket.Client.SendAsync(Encoding.UTF8.GetBytes(head + "2000000000\r\n\r\n{"));
            Assert.AreEqual(0, await socket.Client.ReceiveAsync(new byte[1]), "the server closes the connection");
        }
        server.ThrowIfExited();
    }
}
