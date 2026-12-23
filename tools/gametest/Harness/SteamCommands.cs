using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using HarmonyLib;
using LmpClient;
using LmpClient.Network;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.Steam;
using LmpClient.Windows.Options;
using LmpCommon.Steam;

namespace LmpTestHarness
{
    /// <summary>
    /// Joining a friend without Steam. The two games send each other what Steam would carry.
    /// </summary>
    internal static class SteamCommands
    {
        private static FakeSteam _steam;
        private static IPEndPoint _publicServer;

        public static object Run(string[] args)
        {
            var system = SteamSystem.Singleton;
            switch (args[0])
            {
                case "start":
                    Start(args.Skip(1).ToArray());
                    return null;
                case "owngame":
                    PlayAlone(args[1]);
                    return null;
                case "setting":
                    SettingsSystem.CurrentSettings.SteamGuests = (SteamGuests)Enum.Parse(typeof(SteamGuests), args[1]);
                    return null;
                case "public":
                    _publicServer = args[1] == "0" ? null : new IPEndPoint(IPAddress.Loopback, int.Parse(args[1]));
                    return null;
                case "invite":
                    system.Invite(system.Friends.First());
                    return null;
                case "join":
                    system.Join(system.Friends.First(f => f.CanBeJoined).Id);
                    return null;
                case "password":
                    system.JoinAgain(args[1]);
                    return null;
                case "answer":
                    Question().dialogToDisplay.Options.OfType<DialogGUIButton>().First(b => b.OptionText == args[1]).OptionSelected();
                    return null;
                case "windows":
                    AccessTools.Field(AccessTools.TypeByName("LmpClient.Windows.Steam.SteamDrawer"), "_showInvitations").SetValue(null, true);
                    AccessTools.Field(typeof(OptionsWindow), "_showGeneralSettings").SetValue(null, true);
                    OptionsWindow.Singleton.Display = true;
                    return null;
                case "freeze":
                    var before = _steam.Carried;
                    Thread.Sleep((int)(1000 * float.Parse(args[1], CultureInfo.InvariantCulture)));
                    return _steam.Carried - before;
                default:
                    return State(system);
            }
        }

        /// <summary>
        /// For a game that Steam starts: its Steam is there before the main menu is.
        /// </summary>
        public static void StartFromEnvironment()
        {
            var settings = Environment.GetEnvironmentVariable("HARNESS_STEAM");
            if (_steam == null && !string.IsNullOrEmpty(settings) && HighLogic.LoadedScene == GameScenes.LOADING && MainSystem.UniqueIdentifier != null)
            {
                Harness.BeAnotherPerson();
                Start(settings.Split(' '));
            }
        }

        private static void Start(string[] args)
        {
            if (_steam == null)
                SteamSystem.Singleton.Use(_steam = new FakeSteam(ulong.Parse(args[0]), int.Parse(args[1]), ulong.Parse(args[2]), args[3], int.Parse(args[4]), int.Parse(args[5])));
        }

        private static void PlayAlone(string name)
        {
            HighLogic.SaveFolder = name;
            HighLogic.CurrentGame = GamePersistence.CreateNewGame(name, Game.Modes.SANDBOX, GameParameters.GetDefaultParameters(Game.Modes.SANDBOX, GameParameters.Preset.Normal),
                "Squad/Flags/default", GameScenes.SPACECENTER, EditorFacility.VAB);
            GamePersistence.SaveGame(HighLogic.CurrentGame, "persistent", name, SaveMode.OVERWRITE);
            HighLogic.CurrentGame.Start();
        }

        private static PopupDialog Question() =>
            UnityEngine.Object.FindObjectsOfType<PopupDialog>().FirstOrDefault(d => d.dialogToDisplay?.name == "LmpSteamJoin");

        private static object State(SteamSystem system) => new Dictionary<string, object>
        {
            ["through"] = system.ConnectedThrough,
            ["joining"] = system.Joining,
            ["guests"] = system.Guests,
            ["needsPassword"] = system.NeedsPassword,
            ["presence"] = _steam?.JoinString,
            ["friends"] = system.Friends.ToDictionary(f => f.Name, f => f.CanBeJoined),
            ["question"] = Question()?.dialogToDisplay.message,
            ["server"] = NetworkMain.ClientConnection.ServerConnection?.RemoteEndPoint.ToString(),
            ["steamCalls"] = RealSteam.Calls,
        };

        /// <summary>
        /// Every function of Steam's library is behind one of these.
        /// </summary>
        [HarmonyPatch]
        private static class RealSteam
        {
            public static int Calls;

            private static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new[]
            {
                AccessTools.Method(typeof(Steamworks.SteamAPI), "Init"),
                AccessTools.Method(typeof(Steamworks.InteropHelp), "TestIfAvailableClient"),
            };

            private static void Prefix() => Calls++;
        }

        /// <summary>
        /// Test servers are never on the internet.
        /// </summary>
        [HarmonyPatch(typeof(SteamGuest), nameof(SteamGuest.PublicServer), MethodType.Getter)]
        private static class PublicServer
        {
            private static void Postfix(ref IPEndPoint __result) => __result = _publicServer ?? __result;
        }

        private sealed class FakeSteam : ISteamLink
        {
            private readonly UdpClient _socket;
            private readonly SteamFriend _friend;
            private readonly IPEndPoint _friendAddress;
            private readonly TimeSpan _delay;
            private readonly Random _random = new Random();
            private readonly ConcurrentQueue<Action> _forMainThread = new ConcurrentQueue<Action>();
            private readonly Dictionary<int, Queue<KeyValuePair<DateTime, byte[]>>> _received = new Dictionary<int, Queue<KeyValuePair<DateTime, byte[]>>>();
            private volatile bool _accepted, _knocked;
            private DateTime _nextNews;
            private int _carried;

            public event Action<string> JoinRequested;
            public event Action<ulong> Knocked;
            public event Action<ulong> Unreachable { add { } remove { } }

            public FakeSteam(ulong me, int port, ulong friend, string friendName, int friendPort, int delay)
            {
                Me = me;
                _friend = new SteamFriend { Id = friend, Name = friendName };
                _friendAddress = new IPEndPoint(IPAddress.Loopback, friendPort);
                _delay = TimeSpan.FromMilliseconds(delay);
                _socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
                new Thread(Receive) { IsBackground = true }.Start();
            }

            public ulong Me { get; }
            public string JoinString { get; private set; }
            public int Carried => _carried;

            private void Receive()
            {
                var sender = new IPEndPoint(IPAddress.Any, 0);
                while (true)
                {
                    byte[] data;
                    try
                    {
                        data = _socket.Receive(ref sender);
                    }
                    catch (ObjectDisposedException)
                    {
                        return;
                    }
                    catch (SocketException)
                    {
                        continue; // the other game has not started its Steam yet
                    }

                    var text = Encoding.UTF8.GetString(data, 1, data.Length - 1);
                    switch (data[0])
                    {
                        case 0:
                            _forMainThread.Enqueue(() => _friend.CanBeJoined = SteamJoinString.TryParse(text, out var host) && host == _friend.Id);
                            break;
                        case 1:
                            _forMainThread.Enqueue(() => JoinRequested?.Invoke(text));
                            break;
                        default:
                            lock (_received)
                            {
                                if (!_received.TryGetValue(data[0], out var queue)) _received[data[0]] = queue = new Queue<KeyValuePair<DateTime, byte[]>>();
                                queue.Enqueue(new KeyValuePair<DateTime, byte[]>(DateTime.UtcNow + _delay, data));
                            }

                            if (!_accepted && !_knocked)
                            {
                                _knocked = true;
                                _forMainThread.Enqueue(() => Knocked?.Invoke(_friend.Id));
                            }

                            break;
                    }
                }
            }

            private void Tell(byte kind, byte[] body, int length)
            {
                var data = new byte[length + 1];
                data[0] = kind;
                Buffer.BlockCopy(body, 0, data, 1, length);
                try
                {
                    lock (_socket) _socket.Send(data, data.Length, _friendAddress);
                }
                catch (SocketException)
                {
                    // The other game has not started its Steam yet.
                }
            }

            private void Tell(byte kind, string text) => Tell(kind, Encoding.UTF8.GetBytes(text), Encoding.UTF8.GetByteCount(text));

            public void Update()
            {
                while (_forMainThread.TryDequeue(out var action)) action();
                if (DateTime.UtcNow < _nextNews) return;
                _nextNews = DateTime.UtcNow.AddSeconds(1);
                Tell(0, JoinString ?? "");
            }

            public void Stop() => _socket.Close();

            public void ShowJoin(string joinString)
            {
                JoinString = joinString;
                _nextNews = DateTime.MinValue;
            }

            public bool Invite(ulong friend, string joinString)
            {
                Tell(1, joinString);
                return true;
            }

            public List<SteamFriend> Friends() => new List<SteamFriend> { _friend };
            public string NameOf(ulong player) => player == _friend.Id ? _friend.Name : player.ToString();
            public bool IsFriend(ulong player) => player == _friend.Id;
            public void Accept(ulong player) => _accepted = true;

            public void Send(ulong player, byte[] data, int length, bool reliable, int channel)
            {
                _accepted = true; // as Steam does: whom we write to may answer
                Interlocked.Increment(ref _carried);
                lock (_random)
                    if (!reliable && _random.Next(100) == 0) return;
                Tell((byte)channel, data, length);
            }

            public bool TryReceive(byte[] buffer, int channel, out int length, out ulong player)
            {
                length = 0;
                player = _friend.Id;
                byte[] data;
                lock (_received)
                {
                    if (!_accepted || !_received.TryGetValue(channel, out var queue) || queue.Count == 0 || queue.Peek().Key > DateTime.UtcNow) return false;
                    data = queue.Dequeue().Value;
                }

                Interlocked.Increment(ref _carried);
                length = data.Length - 1;
                Buffer.BlockCopy(data, 1, buffer, 0, length);
                return true;
            }

            public void Close(ulong player, int channel)
            {
                _accepted = _knocked = false;
                lock (_received) _received.Remove(channel);
            }
        }
    }
}
