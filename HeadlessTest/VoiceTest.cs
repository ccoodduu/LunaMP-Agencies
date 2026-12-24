using HeadlessTest.Infrastructure;
using LmpCommon.Message.Types;
using LmpCommon.Voice;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// The server passes voice on to those who want to hear it, and to nobody else.
/// </summary>
[TestClass]
[DoNotParallelize]
public class VoiceTest
{
    /// <summary>
    /// Local messages need far less than this
    /// </summary>
    private static readonly TimeSpan OnTheWay = TimeSpan.FromMilliseconds(400);

    public TestContext TestContext { get; set; }

    private static byte[] Frame(int number) => Enumerable.Repeat((byte)number, 40).ToArray();

    private static List<BotClient> Bots(params string[] names) => names.Select(name => new BotClient(name, name + "-" + Guid.NewGuid().ToString("N"))).ToList();

    private static int _number;

    /// <summary>
    /// Who hears a message of this speaker
    /// </summary>
    private static async Task<string> WhoHearsAsync(BotClient speaker, IEnumerable<BotClient> all, CancellationToken token, bool onlyMyAgency = false)
    {
        var number = ++_number;
        speaker.Speak(number, onlyMyAgency, Frame(1), Frame(2));
        await Task.Delay(OnTheWay, token);
        var heard = all.SelectMany(bot => bot.Unread.OfType<VoiceSnapshot>().Where(v => v.Number == number).Select(v => (Bot: bot, Voice: v))).ToList();
        foreach (var (_, voice) in heard)
        {
            Assert.AreEqual(speaker.Name, voice.Player, "the server knows better than the message who speaks");
            Assert.AreEqual(2, voice.Frames.Length);
            CollectionAssert.AreEqual(Frame(2), voice.Frames[1]);
        }

        return string.Join(" ", heard.Select(h => h.Bot.Name).OrderBy(n => n));
    }

    [TestMethod]
    public async Task OnlyThoseWhoTakePartHearItAndAgenciesCanStayAmongThemselvesAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token);
        var bots = Bots("Anna", "Bob", "Carl", "Dora");
        var (anna, bob, carl, dora) = (bots[0], bots[1], bots[2], bots[3]);
        try
        {
            foreach (var bot in bots) await bot.ConnectAsync(server.Port, token);
            anna.ArmExpectedDisconnect(reason => reason.Contains("Reconnecting", StringComparison.Ordinal));
            anna.CreateAgency("Common");
            await anna.WaitForDisconnectAsync(token);
            var agency = (await anna.ConnectAsync(server.Port, token)).MyAgencyId;
            bob.RequestJoin(agency);
            await anna.WaitForAsync<JoinRequestSnapshot>(r => r.AgencyId == agency, token);
            bob.ArmExpectedDisconnect(reason => reason.Contains("Reconnecting", StringComparison.Ordinal));
            anna.ApproveJoin(agency, bob.Identity);
            await bob.WaitForDisconnectAsync(token);
            Assert.AreEqual(agency, (await bob.ConnectAsync(server.Port, token)).MyAgencyId);

            Assert.AreEqual("", await WhoHearsAsync(anna, bots, token), "nobody turned voice on");
            foreach (var bot in new[] { anna, bob, carl }) bot.SetVoice(true);
            await Task.Delay(OnTheWay, token);
            Assert.AreEqual("Bob Carl", await WhoHearsAsync(anna, bots, token));
            Assert.AreEqual("Anna Bob", await WhoHearsAsync(carl, bots, token));
            Assert.AreEqual("", await WhoHearsAsync(dora, bots, token), "who does not take part cannot speak either");

            Assert.AreEqual("Bob", await WhoHearsAsync(anna, bots, token, onlyMyAgency: true), "her first words can arrive before her new choice");
            anna.SetVoice(true, onlyMyAgency: true);
            await Task.Delay(OnTheWay, token);
            Assert.AreEqual("Bob", await WhoHearsAsync(anna, bots, token, onlyMyAgency: true));
            Assert.AreEqual("Bob", await WhoHearsAsync(carl, bots, token));
            Assert.AreEqual("Anna Carl", await WhoHearsAsync(bob, bots, token));

            bob.SetVoice(false);
            await Task.Delay(OnTheWay, token);
            Assert.AreEqual("", await WhoHearsAsync(anna, bots, token, onlyMyAgency: true));
            Assert.AreEqual("", await WhoHearsAsync(bob, bots, token));
        }
        finally
        {
            foreach (var bot in bots) await bot.DisposeAsync();
        }
    }

    [TestMethod]
    public async Task TheHostCanTurnVoiceOffAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.Voice = false);
        var bots = Bots("Anna", "Bob");
        try
        {
            foreach (var bot in bots)
            {
                await bot.ConnectAsync(server.Port, token);
                bot.SetVoice(true);
            }

            await Task.Delay(OnTheWay, token);
            Assert.AreEqual("", await WhoHearsAsync(bots[0], bots, token));
        }
        finally
        {
            foreach (var bot in bots) await bot.DisposeAsync();
        }
    }

    /// <summary>
    /// A changed program can send as much as it wants. The others get what a normal speaker needs, and everything else goes on.
    /// </summary>
    [TestMethod]
    public async Task NobodyCanFloodTheOthersAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token);
        var bots = Bots("Anna", "Bob");
        var (anna, bob) = (bots[0], bots[1]);
        try
        {
            foreach (var bot in bots)
            {
                await bot.ConnectAsync(server.Port, token);
                bot.SetVoice(true);
            }

            await Task.Delay(OnTheWay, token);
            anna.Speak(1, new byte[VoiceFormat.MaxFrameBytes + 1]);
            anna.Speak(1, new byte[1], new byte[1], new byte[1]);
            anna.Speak(1);

            var clock = Stopwatch.StartNew();
            var biggest = new byte[VoiceFormat.MaxFrameBytes];
            for (var i = 0; i < 3000; i++)
            {
                anna.Speak(1000 + i, biggest, biggest);
                if (i % 100 == 99) await Task.Delay(20, token);
            }

            await Task.Delay(OnTheWay, token);
            var seconds = clock.Elapsed.TotalSeconds;
            var heard = bob.Unread.OfType<VoiceSnapshot>().ToList();
            var bytes = heard.Sum(v => v.Frames.Sum(f => f.Length) + VoiceAllowance.BytesPerMessage);
            TestContext.WriteLine($"{heard.Count} of 3000 messages in {seconds:F1} s, {bytes} bytes");
            Assert.IsFalse(heard.Any(v => v.Number == 1), "broken messages are not passed on");
            Assert.IsTrue(heard.Count > 5);
            Assert.IsTrue(bytes <= VoiceAllowance.BytesPerSecond * (1 + seconds), $"{bytes} bytes in {seconds} s");

            anna.SendChat("still here", ChatChannel.Global, Guid.Empty);
            await bob.WaitForAsync<ChatSnapshot>(c => c.Text == "still here", token);
            await Task.Delay(1000, token);
            Assert.AreEqual("Bob", await WhoHearsAsync(anna, bots, token));
        }
        finally
        {
            foreach (var bot in bots) await bot.DisposeAsync();
        }
    }

    [TestMethod]
    public async Task ASpeakerNeedsLittleAndNothingIsKeptAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token);
        var bots = Bots("Twelveletter", "Bob");
        var (anna, bob) = (bots[0], bots[1]);
        using Line annasLine = new(server.Port), bobsLine = new(server.Port);
        try
        {
            await anna.ConnectAsync(annasLine.Port, token);
            await bob.ConnectAsync(bobsLine.Port, token);
            foreach (var bot in bots) bot.SetVoice(true);

            await Task.Delay(1000, token);
            const int messages = 100;
            var secret = Encoding.ASCII.GetBytes("TheseAreTheSecretWordsOfTwoPlayersInKSP!");
            var before = (Speaker: annasLine.Bytes.ToServer, Listener: bobsLine.Bytes.ToBot);
            var clock = Stopwatch.StartNew();
            for (var i = 0; i < messages; i++)
            {
                anna.Speak(i * 2, secret, secret);
                var wait = TimeSpan.FromMilliseconds((i + 1) * VoiceFormat.FrameMs * VoiceFormat.MaxFrames) - clock.Elapsed;
                if (wait > TimeSpan.Zero) await Task.Delay(wait, token);
            }

            var seconds = clock.Elapsed.TotalSeconds;
            await Task.Delay(OnTheWay, token);
            var up = (annasLine.Bytes.ToServer - before.Speaker) / seconds;
            var down = (bobsLine.Bytes.ToBot - before.Listener) / seconds;
            var heard = bob.Unread.OfType<VoiceSnapshot>().ToList();
            TestContext.WriteLine($"{heard.Count} messages, {up:F0} bytes per second from the speaker and {down:F0} to the listener, with everything else");
            Assert.AreEqual(messages, heard.Count);
            CollectionAssert.AreEqual(secret, heard[0].Frames[0]);
            Assert.IsTrue(up > 2000 && up < 4100 && down > 2000 && down < 4100, $"{up} and {down} bytes per second");

            await server.SendCommandAsync("/backup now", token);
            await Task.Delay(1000, token);
            foreach (var file in Directory.EnumerateFiles(server.Root, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith("lock")))
                Assert.IsFalse(Contains(file, secret), $"{file} contains what was said");
            Assert.IsFalse(server.LogTail.Contains("SecretWords", StringComparison.Ordinal));
        }
        finally
        {
            foreach (var bot in bots) await bot.DisposeAsync();
        }
    }

    private static bool Contains(string file, byte[] words)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var content = new MemoryStream();
        stream.CopyTo(content);
        return content.ToArray().AsSpan().IndexOf(words) >= 0;
    }
}
