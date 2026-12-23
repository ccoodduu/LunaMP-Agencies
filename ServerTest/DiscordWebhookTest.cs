using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using Server.Discord;
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ServerTest
{
    /// <summary>
    /// Messages to a web server on this computer that plays Discord, also a slow and an angry one.
    /// </summary>
    [TestClass]
    public class DiscordWebhookTest
    {
        private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(50);
        private readonly CancellationTokenSource _stop = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        private readonly ConcurrentQueue<(DateTime Time, JObject Body)> _received = new ConcurrentQueue<(DateTime, JObject)>();
        private readonly HttpListener _discord = new HttpListener();
        private DiscordWebhook _webhook;
        private Task _running;

        private void Start(Func<int, HttpListenerResponse, Task> answer)
        {
            int port;
            using (var probe = new TcpListener(IPAddress.Loopback, 0))
            {
                probe.Start();
                port = ((IPEndPoint)probe.LocalEndpoint).Port;
            }
            _discord.Prefixes.Add($"http://127.0.0.1:{port}/");
            _discord.Start();
            _ = Task.Run(async () =>
            {
                for (var number = 1; ; number++)
                {
                    var context = await _discord.GetContextAsync();
                    using (var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8)) _received.Enqueue((DateTime.UtcNow, JObject.Parse(await reader.ReadToEndAsync())));
                    context.Response.StatusCode = 204;
                    await answer(number, context.Response);
                    context.Response.Close();
                }
            });
            Assert.IsTrue(DiscordWebhook.TryParse($"http://127.0.0.1:{port}/api/webhooks/1/secret", out var address));
            _webhook = new DiscordWebhook(address, Pause);
        }

        private void Run() => _running = _webhook.RunAsync(_stop.Token);

        private async Task<string[]> ReceivedAsync(int count)
        {
            while (_received.Count < count) await Task.Delay(10, _stop.Token);
            return _received.Select(r => (string)r.Body["content"]).ToArray();
        }

        [TestCleanup]
        public void Cleanup()
        {
            _stop.Cancel();
            _running?.Wait(TimeSpan.FromSeconds(5));
            _discord.Close();
        }

        [TestMethod]
        public async Task WaitingLinesGoInOneMessageAndNobodyIsMentioned()
        {
            Start((number, response) => Task.CompletedTask);
            _webhook.Tell("Anna is online");
            _webhook.Tell("Bob is online");
            Run();
            Assert.AreEqual("Anna is online\nBob is online", (await ReceivedAsync(1)).Single());
            Assert.AreEqual(0, _received.Single().Body["allowed_mentions"]["parse"].Count());
        }

        [TestMethod]
        public async Task AMessageThatDiscordHasNoTimeForIsSentAgainAfterThePauseItAsksFor()
        {
            Start(async (number, response) =>
            {
                if (number > 1) return;
                response.StatusCode = 429;
                await response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes("{\"retry_after\": 1.2}"));
            });
            _webhook.Tell("Hello");
            Run();
            CollectionAssert.AreEqual(new[] { "Hello", "Hello" }, await ReceivedAsync(2));
            var times = _received.Select(r => r.Time).ToArray();
            Assert.IsTrue((times[1] - times[0]).TotalSeconds >= 1.15, $"{(times[1] - times[0]).TotalSeconds} s");
        }

        [TestMethod]
        public async Task ADiscordThatDoesNotAnswerHoldsUpNobodyAndOldLinesAreDropped()
        {
            var silence = new TaskCompletionSource<bool>();
            Start((number, response) => number == 1 ? silence.Task : Task.CompletedTask);
            _webhook.Tell("first");
            Run();
            await ReceivedAsync(1);
            var watch = Stopwatch.StartNew();
            for (var i = 0; i < 1000; i++) _webhook.Tell($"line {i}");
            Assert.IsTrue(watch.ElapsedMilliseconds < 500, $"{watch.ElapsedMilliseconds} ms for 1000 lines");
            silence.SetResult(true);
            Assert.AreEqual(string.Join("\n", Enumerable.Range(950, 50).Select(i => $"line {i}")), (await ReceivedAsync(2))[1]);

            _stop.Cancel();
            await _running.WaitAsync(TimeSpan.FromSeconds(5));
        }

        [TestMethod]
        public async Task AWebhookThatWasDeletedIsNotAskedAgain()
        {
            Start((number, response) =>
            {
                response.StatusCode = 404;
                return Task.CompletedTask;
            });
            _webhook.Tell("Hello");
            Run();
            await _running.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.AreEqual(1, _received.Count);
        }

        [TestMethod]
        public async Task LongListsAreSplitBelowDiscordsLimitOf2000()
        {
            Start((number, response) => Task.CompletedTask);
            for (var i = 0; i < 10; i++) _webhook.Tell(new string('x', 500));
            _webhook.Tell(new string('y', 5000));
            Run();
            while (!(await ReceivedAsync(1)).Any(m => m.Contains('y'))) await Task.Delay(10, _stop.Token);
            Assert.IsTrue((await ReceivedAsync(1)).All(m => m.Length <= 2000));
        }

        [TestMethod]
        public void OnlyDiscordOrThisComputerIsAnAddress()
        {
            foreach (var good in new[] { "https://discord.com/api/webhooks/1/abc", " https://discordapp.com/api/webhooks/1/abc\n", "http://127.0.0.1:8080/x" })
                Assert.IsTrue(DiscordWebhook.TryParse(good, out _), good);
            foreach (var bad in new[] { null, "", "abc", "http://discord.com/api/webhooks/1/abc", "https://discord.com.example.org/api/webhooks/1/abc", "https://example.org/", "https://discord.com/channels/1" })
                Assert.IsFalse(DiscordWebhook.TryParse(bad, out _), bad);
        }

        [TestMethod]
        public void NamesFromPlayersAreShownAsTheyAre()
        {
            Assert.AreEqual(@"\[free\]\(https\://example.org\) \@everyone \*x\*", DiscordWebhook.Plain("[free](https://example.org) @everyone *x*"));
        }
    }
}
