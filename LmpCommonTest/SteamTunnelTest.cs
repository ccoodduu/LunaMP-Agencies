using Lidgren.Network;
using LmpCommon.Message;
using LmpCommon.Message.Data.Settings;
using LmpCommon.Steam;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;

namespace LmpCommonTest
{
    [TestClass]
    public class SteamTunnelTest
    {
        private const ulong Host = 76561198000000001, Guest = 76561198000000002, Stranger = 76561198000000003;
        private static readonly IPEndPoint Local = new IPEndPoint(IPAddress.Loopback, 8800);
        private static readonly IPEndPoint Remote = new IPEndPoint(IPAddress.Parse("8.8.8.8"), 8800);

        [TestMethod]
        public void JoinStringNamesOnePerson()
        {
            Assert.IsTrue(SteamJoinString.TryParse(SteamJoinString.For(Host), out var friend));
            Assert.AreEqual(Host, friend);
            foreach (var wrong in new[] { null, "", "LmpAgencies:steam:", "LmpAgencies:steam:-1", "LmpAgencies:steam:12", "CMS21Together:steam:76561198000000001",
                         "LmpAgencies:steam:76561198000000001 -logFile x", "LmpAgencies:steam:103582791429521408" })
                Assert.IsFalse(SteamJoinString.TryParse(wrong, out _), wrong);
        }

        [TestMethod]
        public void JoinStringIsFoundOnTheCommandLine()
        {
            Assert.IsTrue(SteamJoinString.TryFind(new[] { "KSP_x64.exe", "-popupwindow", "+connect", SteamJoinString.For(Host) }, out var friend));
            Assert.AreEqual(Host, friend);
            Assert.IsTrue(SteamJoinString.TryFind(new[] { "KSP_x64.exe", SteamJoinString.For(Guest) }, out friend));
            Assert.AreEqual(Guest, friend);
            Assert.IsFalse(SteamJoinString.TryFind(new[] { "KSP_x64.exe", "+connect" }, out _));
        }

        [DataTestMethod]
        [DataRow(SteamGuests.Friends, true, false, true)]
        [DataRow(SteamGuests.Friends, false, false, false)]
        [DataRow(SteamGuests.Friends, false, true, false)]
        [DataRow(SteamGuests.Invited, true, false, false)]
        [DataRow(SteamGuests.Invited, true, true, true)]
        [DataRow(SteamGuests.Invited, false, true, false)]
        [DataRow(SteamGuests.Nobody, true, true, false)]
        public void ThePlayerDecidesWhoMayAsk(SteamGuests setting, bool isFriend, bool invited, bool may)
        {
            var rules = new SteamRules { Guests = setting };
            if (invited) rules.Invite(Guest);
            Assert.AreEqual(may, rules.MayAsk(Guest, isFriend));
        }

        [TestMethod]
        public void TheServerDecidesWhetherPlayersCanBringFriends()
        {
            var rules = new SteamRules();
            Assert.AreEqual(SteamRefusal.NotOnServer, rules.Refuses);
            rules.Plays(Remote, false, false);
            Assert.IsNull(rules.Refuses);
            Assert.AreEqual(Remote, rules.Server);
            rules.Plays(Remote, false, true);
            Assert.AreEqual(SteamRefusal.OnlyThroughHost, rules.Refuses);
            Assert.IsNull(rules.Server);
            rules.Plays(Local, false, true);
            Assert.IsNull(rules.Refuses, "the host plays on the computer of the server");
            rules.Plays(new IPEndPoint(IPAddress.Loopback.MapToIPv6(), 8800), false, true);
            Assert.IsNull(rules.Refuses, "Lidgren writes 127.0.0.1 as ::ffff:127.0.0.1");

            var home = IPAddress.Parse("192.168.1.5");
            rules = new SteamRules(address => address.Equals(home));
            rules.Plays(new IPEndPoint(home, 8800), false, true);
            Assert.IsNull(rules.Refuses, "the host uses the address in the home network");
            rules.Plays(new IPEndPoint(IPAddress.Parse("192.168.1.6"), 8800), false, true);
            Assert.AreEqual(SteamRefusal.OnlyThroughHost, rules.Refuses);
            foreach (var onlyThroughHost in new[] { true, false })
            {
                rules.Plays(Local, true, onlyThroughHost);
                Assert.AreEqual(SteamRefusal.IsGuest, rules.Refuses, "the server of a guest seems to be on this computer");
            }
        }

        [TestMethod]
        public void SteamShowsJoinOnlyWhenFriendsMay()
        {
            var rules = new SteamRules();
            rules.Plays(Local, false, false);
            foreach (var (guests, shows, invite) in new[] { (SteamGuests.Friends, true, true), (SteamGuests.Invited, false, true), (SteamGuests.Nobody, false, false) })
            {
                rules.Guests = guests;
                Assert.AreEqual(shows, rules.ShowsJoin, guests.ToString());
                Assert.AreEqual(invite, rules.CanInvite, guests.ToString());
            }

            rules.Guests = SteamGuests.Friends;
            rules.Plays(null, false, false);
            Assert.IsFalse(rules.ShowsJoin || rules.CanInvite);
        }

        [DataTestMethod]
        [DataRow("8.8.8.8", true)]
        [DataRow("100.63.0.1", true)]
        [DataRow("100.64.0.1", false)]
        [DataRow("100.127.9.9", false)]
        [DataRow("10.1.2.3", false)]
        [DataRow("172.16.0.1", false)]
        [DataRow("172.32.0.1", true)]
        [DataRow("192.168.1.2", false)]
        [DataRow("169.254.1.2", false)]
        [DataRow("127.0.0.1", false)]
        [DataRow("0.0.0.0", false)]
        [DataRow("239.1.1.1", false)]
        [DataRow("::ffff:192.168.1.2", false)]
        [DataRow("::ffff:8.8.8.8", true)]
        [DataRow("::1", false)]
        [DataRow("fe80::1", false)]
        [DataRow("fd12::1", false)]
        [DataRow("2a00:1450:400f::1", true)]
        public void OnlyAnAddressOnTheInternetIsTold(string address, bool told)
        {
            var frame = TunnelFrame.Welcome(7, 9, new IPEndPoint(IPAddress.Parse(address), 8801));
            var server = TunnelFrame.PublicServer(frame, frame.Length);
            Assert.AreEqual(told ? new IPEndPoint(TunnelFrame.Unmapped(IPAddress.Parse(address)), 8801) : null, server);
        }

        [TestMethod]
        public void AnAddressThatIsNotOnTheInternetIsNotBelieved()
        {
            var frame = TunnelFrame.Welcome(7, 9, Remote);
            new byte[] { 192, 168, 1, 1 }.CopyTo(frame, 9);
            Assert.IsNull(TunnelFrame.PublicServer(frame, frame.Length));
            Assert.IsNull(TunnelFrame.PublicServer(frame, 5));
            Assert.IsNull(TunnelFrame.PublicServer(frame, 6));
        }

        [DataTestMethod]
        [DataRow(1, 1)]
        [DataRow(1190, 1)]
        [DataRow(1191, 2)]
        [DataRow(1408, 2)]
        [DataRow(8196, 7)]
        [DataRow(9520, 8)]
        public void PacketsOfAnySizeArriveWhole(int size, int expectedFrames)
        {
            var packet = Enumerable.Range(0, size).Select(i => (byte)(i * 7)).ToArray();
            var frames = Cut(new PacketParts(5), packet);
            Assert.AreEqual(expectedFrames, frames.Count);
            Assert.IsTrue(frames.All(f => f.Length <= TunnelFrame.MaxSize));

            frames.Reverse();
            var whole = Whole(new PacketParts(5), frames.Concat(frames));
            Assert.AreEqual(size <= 1190 ? 2 : 1, whole.Count, "a duplicate of a part does not make a second packet");
            CollectionAssert.AreEqual(packet, whole[0]);
        }

        [TestMethod]
        public void PartsOfDifferentPacketsOrConnectionsAreNeverMixed()
        {
            var sender = new PacketParts(5);
            var first = Cut(sender, Enumerable.Repeat((byte)1, 3000).ToArray());
            var rest = Enumerable.Range(0, 31).SelectMany(_ => Cut(sender, new byte[] { 9 })).ToList();
            var second = Cut(sender, Enumerable.Repeat((byte)2, 3000).ToArray());
            Assert.AreEqual(31, rest.Count);

            // The second packet uses the place of the first one, which misses its last part.
            var receiver = new PacketParts(5);
            var whole = Whole(receiver, first.Take(2).Concat(second));
            Assert.AreEqual(1, whole.Count);
            Assert.IsTrue(whole[0].All(b => b == 2));
            Assert.AreEqual(0, Whole(receiver, first.Skip(2)).Count);
            Assert.AreEqual(0, Whole(new PacketParts(6), second).Count);
        }

        [TestMethod]
        public void DamagedFramesAreIgnored()
        {
            var random = new Random(1);
            var receiver = new PacketParts(5);
            var good = Cut(new PacketParts(5), new byte[3000]);
            for (var i = 0; i < 20000; i++)
            {
                var frame = (byte[])good[random.Next(good.Count)].Clone();
                frame[5] = (byte)random.Next(256);
                receiver.TryAdd(frame, random.Next(frame.Length + 1), out _);
            }

            Assert.AreEqual(0, Cut(new PacketParts(5), new byte[9521]).Count);
            Assert.AreEqual(0, Cut(new PacketParts(5), new byte[] { 140, 0, 0, 0, 0 }).Count, "Lidgren's question for larger packets");
        }

        [TestMethod]
        public void TheSettingOfTheServerReachesTheClient()
        {
            var factory = new ServerMessageFactory();
            var peer = new NetClient(new NetPeerConfiguration("SteamSettings"));
            var lengths = new List<int>();
            foreach (var only in new[] { true, false })
            {
                var source = factory.CreateNewMessageData<SettingsReplyMsgData>();
                source.SteamOnlyThroughHost = only;
                source.AgencyClaimLaunchSites = true;
                var outgoing = peer.CreateMessage();
                source.Serialize(outgoing);
                lengths.Add(outgoing.LengthBits);
                var incoming = peer.CreateIncomingMessage(NetIncomingMessageType.Data, outgoing.ReadBytes(outgoing.LengthBytes));
                incoming.LengthBits = outgoing.LengthBits;
                var parsed = factory.CreateNewMessageData<SettingsReplyMsgData>();
                parsed.SteamOnlyThroughHost = !only;
                parsed.Deserialize(incoming);
                Assert.AreEqual(only, parsed.SteamOnlyThroughHost);
                Assert.IsTrue(parsed.AgencyClaimLaunchSites);
            }

            Assert.AreEqual(1, lengths[0] - lengths[1], "nothing is written while the setting is off");
        }

        [TestMethod, Timeout(60000)]
        public void LidgrenPlaysThroughTheTunnelWithLostPackets()
        {
            const int messages = 400;
            using var server = new Echo();
            var steam = new FakeSteam(0.03);
            var rules = new SteamRules();
            rules.Plays(server.Address, false, false);
            using var host = new SteamHost(steam.Of(Host), rules, TimeSpan.FromSeconds(10), Console.WriteLine);
            using var guest = new SteamGuest(steam.Of(Guest), Host, TimeSpan.FromSeconds(10), Console.WriteLine);
            var client = Join(guest);
            Assert.IsNull(guest.PublicServer);
            Assert.AreEqual(1, host.Guests);
            var random = new Random(3);
            var sent = Enumerable.Range(0, messages).Select(i => { var b = new byte[random.Next(1, 6000)]; random.NextBytes(b); return b; }).ToList();
            foreach (var body in sent)
            {
                var message = client.CreateMessage();
                message.Write(body);
                client.SendMessage(message, NetDeliveryMethod.ReliableOrdered);
            }

            var received = new List<byte[]>();
            WaitFor("every answer", () =>
            {
                while (client.ReadMessage() is { } message)
                    if (message.MessageType == NetIncomingMessageType.Data) received.Add(message.ReadBytes(message.LengthBytes));
                return received.Count >= messages;
            }, 40);
            for (var i = 0; i < messages; i++) CollectionAssert.AreEqual(sent[i], received[i], $"message {i}");
            Assert.IsTrue(steam.Lost > 0);

            // The friend leaves the server. The guest hears it, and its goodbye still reaches the server. Lidgren says goodbye only once, so nothing gets lost now.
            steam.Loss = 0;
            rules.Plays(null, false, false);
            WaitFor("the guest hears it", () => guest.State == SteamGuestState.FriendLeft);
            client.Disconnect("friend left");
            WaitFor("the server knows that the guest left", () => server.Goodbyes.Contains("friend left"), 3);
            WaitFor("the guest is gone", () => host.Guests == 0);
        }

        [TestMethod, Timeout(60000)]
        public void QuittingLetsTheGoodbyesThrough()
        {
            using var server = new Echo();
            var steam = new FakeSteam(0);
            var rules = new SteamRules();
            rules.Plays(server.Address, false, false);
            using (var host = new SteamHost(steam.Of(Host), rules, TimeSpan.FromSeconds(10), Console.WriteLine))
            {
                using (var guest = new SteamGuest(steam.Of(Guest), Host, TimeSpan.FromSeconds(10), Console.WriteLine))
                    Join(guest).Shutdown("guest quits");
                Assert.IsTrue(server.Goodbyes.Contains("guest quits"));

                using var again = new SteamGuest(steam.Of(Guest), Host, TimeSpan.FromSeconds(10), Console.WriteLine);
                var second = Join(again);
                var watcher = new Thread(() =>
                {
                    WaitFor("the guest hears it", () => again.State == SteamGuestState.FriendLeft);
                    second.Disconnect("host quits");
                });
                watcher.Start();
                host.Dispose();
                Assert.IsTrue(server.Goodbyes.Contains("host quits"));
                watcher.Join();
            }
        }

        [TestMethod, Timeout(60000)]
        public void TheFriendAnswersByTheRules()
        {
            var steam = new FakeSteam(0);
            steam.Strangers.Add(Stranger);
            var rules = new SteamRules();
            using var host = new SteamHost(steam.Of(Host), rules, TimeSpan.FromSeconds(10), Console.WriteLine);

            SteamGuest Ask(ulong player, double seconds = 0.7)
            {
                using var guest = new SteamGuest(steam.Of(player), Host, TimeSpan.FromSeconds(seconds), Console.WriteLine);
                WaitFor("an answer or none", () => guest.State != SteamGuestState.Asking);
                return guest;
            }

            var refused = Ask(Guest);
            Assert.AreEqual((SteamGuestState.Refused, SteamRefusal.NotOnServer), (refused.State, refused.Refusal));
            rules.Plays(Remote, false, true);
            refused = Ask(Guest);
            Assert.AreEqual((SteamGuestState.Refused, SteamRefusal.OnlyThroughHost), (refused.State, refused.Refusal));

            rules.Plays(Remote, false, false);
            Assert.AreEqual(SteamGuestState.NoAnswer, Ask(Stranger).State);
            var welcome = Ask(Guest);
            Assert.AreEqual(SteamGuestState.Open, welcome.State);
            Assert.AreEqual(Remote, welcome.PublicServer);
            var number = welcome.ServerNumber;
            rules.Plays(Local, false, false);
            Assert.AreNotEqual(number, Ask(Guest).ServerNumber, "another server");
            rules.Plays(null, false, false);
            rules.Plays(Remote, false, false);
            Assert.AreEqual(number, Ask(Guest).ServerNumber, "the first one again");

            rules.Guests = SteamGuests.Invited;
            Assert.AreEqual(SteamGuestState.NoAnswer, Ask(Guest).State);
            rules.Invite(Guest);
            Assert.AreEqual(SteamGuestState.Open, Ask(Guest).State);
            rules.Guests = SteamGuests.Nobody;
            Assert.AreEqual(SteamGuestState.NoAnswer, Ask(Guest).State);

            rules.Guests = SteamGuests.Friends;
            var many = Enumerable.Range(10, SteamHost.MaxGuests + 1)
                .Select(i => new SteamGuest(steam.Of(Host + (ulong)i), Host, TimeSpan.FromSeconds(5), Console.WriteLine)).ToList();
            WaitFor("everybody has an answer", () => many.All(g => g.State != SteamGuestState.Asking));
            Assert.AreEqual(1, many.Count(g => g.State == SteamGuestState.Refused && g.Refusal == SteamRefusal.Full));
            foreach (var guest in many) guest.Leave();
        }

        [TestMethod, Timeout(60000)]
        public void ASilentGuestIsForgottenAndCanComeBack()
        {
            var steam = new FakeSteam(0);
            var rules = new SteamRules();
            rules.Plays(Remote, false, false);
            using var host = new SteamHost(steam.Of(Host), rules, TimeSpan.FromSeconds(3), Console.WriteLine);
            Account first = steam.Of(Guest), second = steam.Of(Guest);
            using var crashed = new SteamGuest(first, Host, TimeSpan.FromSeconds(5), Console.WriteLine);
            WaitFor("open", () => crashed.State == SteamGuestState.Open);
            first.Unplugged = true;
            using var back = new SteamGuest(second, Host, TimeSpan.FromSeconds(5), Console.WriteLine);
            WaitFor("open again", () => back.State == SteamGuestState.Open);
            Assert.AreEqual(1, host.Guests);
            Thread.Sleep(4000);
            Assert.AreEqual(1, host.Guests, "LMP says nothing yet, but the guest is there");
            second.Unplugged = true;
            WaitFor("silence ends it", () => host.Guests == 0, 6);
        }

        private static NetClient Join(SteamGuest guest)
        {
            WaitFor("the friend answers", () => guest.State == SteamGuestState.Open);
            var client = new NetClient(new NetPeerConfiguration("tunnel") { MaximumTransmissionUnit = 1408, AutoExpandMTU = true });
            client.Start();
            client.Connect(guest.LocalEndPoint);
            // Lidgren shows a new status when its message is read.
            WaitFor("connected", () => client.ReadMessage() != null && client.ConnectionStatus == NetConnectionStatus.Connected);
            return client;
        }

        private static void WaitFor(string what, Func<bool> condition, double seconds = 15)
        {
            var end = DateTime.UtcNow.AddSeconds(seconds);
            while (!condition())
            {
                if (DateTime.UtcNow > end) throw new TimeoutException(what);
                Thread.Sleep(5);
            }
        }

        private static List<byte[]> Cut(PacketParts parts, byte[] packet)
        {
            var frames = new List<byte[]>();
            parts.Send(packet, packet.Length, (frame, length) => frames.Add(frame.Take(length).ToArray()));
            return frames;
        }

        private static List<byte[]> Whole(PacketParts parts, IEnumerable<byte[]> frames)
        {
            var packets = new List<byte[]>();
            foreach (var frame in frames)
                if (parts.TryAdd(frame, frame.Length, out var packet)) packets.Add(packet.ToArray());
            return packets;
        }

        /// <summary>Answers every message with itself.</summary>
        private sealed class Echo : IDisposable
        {
            private readonly NetServer _peer = new NetServer(new NetPeerConfiguration("tunnel") { LocalAddress = IPAddress.Loopback });
            private volatile bool _stop;
            private readonly Thread _thread;

            public ConcurrentQueue<string> Goodbyes { get; } = new ConcurrentQueue<string>();
            public IPEndPoint Address => new IPEndPoint(IPAddress.Loopback, _peer.Port);

            public Echo()
            {
                _peer.Start();
                _thread = new Thread(Run);
                _thread.Start();
            }

            private void Run()
            {
                while (!_stop)
                {
                    var message = _peer.ReadMessage();
                    if (message == null)
                    {
                        Thread.Sleep(1);
                        continue;
                    }

                    if (message.MessageType == NetIncomingMessageType.StatusChanged && (NetConnectionStatus)message.ReadByte() == NetConnectionStatus.Disconnected)
                        Goodbyes.Enqueue(message.ReadString());
                    if (message.MessageType != NetIncomingMessageType.Data) continue;

                    var answer = _peer.CreateMessage();
                    answer.Write(message.ReadBytes(message.LengthBytes));
                    _peer.SendMessage(answer, message.SenderConnection, NetDeliveryMethod.ReliableOrdered);
                }
            }

            public void Dispose()
            {
                _stop = true;
                _thread.Join();
                _peer.Shutdown("end");
            }
        }

        /// <summary>Loses unreliable packets and swaps some, as Steam may.</summary>
        private sealed class FakeSteam
        {
            private readonly ConcurrentDictionary<(ulong, int), ConcurrentQueue<(ulong, byte[])>> _boxes =
                new ConcurrentDictionary<(ulong, int), ConcurrentQueue<(ulong, byte[])>>();
            public readonly Random Random = new Random(5);
            public double Loss;

            public HashSet<ulong> Strangers { get; } = new HashSet<ulong>();
            public int Lost;

            public FakeSteam(double loss) => Loss = loss;

            public Account Of(ulong player) => new Account(this, player);

            public ConcurrentQueue<(ulong, byte[])> Box(ulong player, int channel) =>
                _boxes.GetOrAdd((player, channel), _ => new ConcurrentQueue<(ulong, byte[])>());
        }

        private sealed class Account : ISteamPackets
        {
            private readonly FakeSteam _steam;
            private readonly ulong _me;
            public volatile bool Unplugged;

            public Account(FakeSteam steam, ulong me)
            {
                _steam = steam;
                _me = me;
            }

            public bool IsFriend(ulong player) => !_steam.Strangers.Contains(player);

            public void Send(ulong player, byte[] data, int length, bool reliable, int channel)
            {
                Assert.IsTrue(length <= TunnelFrame.MaxSize);
                if (Unplugged) return;
                lock (_steam.Random)
                {
                    if (!reliable && _steam.Random.NextDouble() < _steam.Loss)
                    {
                        _steam.Lost++;
                        return;
                    }
                }

                _steam.Box(player, channel).Enqueue((_me, data.Take(length).ToArray()));
            }

            public bool TryReceive(byte[] buffer, int channel, out int length, out ulong player)
            {
                length = 0;
                player = 0;
                if (Unplugged || !_steam.Box(_me, channel).TryDequeue(out var packet)) return false;
                packet.Item2.CopyTo(buffer, 0);
                length = packet.Item2.Length;
                player = packet.Item1;
                return true;
            }

            public void Close(ulong player, int channel)
            {
            }
        }
    }
}
