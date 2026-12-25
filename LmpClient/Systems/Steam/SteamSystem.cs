using HarmonyLib;
using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Network;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Connection;
using LmpCommon.Enums;
using LmpCommon.Steam;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using UnityEngine;

namespace LmpClient.Systems.Steam
{
    /// <summary>
    /// Joins Steam friends and lets them join, see docs/design/steam.md
    /// </summary>
    public class SteamSystem : System<SteamSystem>
    {
        private enum Step
        {
            Nothing,
            ReachMainMenu,
            Ask,
            ConnectDirectly,
            ConnectThroughFriend
        }

        private static readonly TimeSpan Patience = TimeSpan.FromMinutes(1);
        private const float SecondsBetweenLooks = 5;
        /// <summary>How long we go on answering friends while nobody can join.</summary>
        private const float SecondsToAnswer = 30;

        private readonly Dictionary<(ulong Friend, uint Server), string> _passwords = new Dictionary<(ulong, uint), string>();
        private ulong? _commandLineFriend;
        private bool _broken;
        private float _nextLook;
        private float _answerUntil;
        private bool _showsJoin;
        private SteamHost _host;
        private SteamGuest _guest;
        private SteamGuest _formerGuest;
        private bool _throughFriend;
        private Step _step;
        private ulong _friend;
        private uint _server;
        private bool _quiet;

        public SteamSystem() => SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, FollowSteam));

        public override string SystemName { get; } = nameof(SteamSystem);
        protected override bool AlwaysEnabled => true;

        /// <summary>Or null without Steam.</summary>
        public ISteamLink Link { get; private set; }

        /// <summary>What the player has to do about it.</summary>
        public static string WhyNoSteam => KspSteamLink.Refused ? Text.SteamRefuses : Text.NoSteam;
        public SteamRules Rules { get; } = new SteamRules();
        public List<SteamFriend> Friends { get; private set; } = new List<SteamFriend>();

        /// <summary>Players in this server through our game.</summary>
        public int Guests => _host?.Guests ?? 0;

        /// <summary>The name of the friend whose game our connection goes through, or null.</summary>
        public string ConnectedThrough => _throughFriend ? FriendName : null;

        public bool Joining => _step != Step.Nothing;
        public string FriendName { get; private set; }

        /// <summary>The server refused the last attempt for want of the right password.</summary>
        public bool NeedsPassword { get; private set; }

        private static SteamText Text => LocalizationContainer.SteamText;

        #region Steam

        public void Use(ISteamLink link)
        {
            Link = link;
            link.JoinRequested += JoinRequested;
            link.Knocked += Knocked;
            link.Unreachable += player =>
            {
                if (_guest != null && _guest.Friend == player) _guest.Unreachable();
            };
            _nextLook = 0;
            LunaLog.Log("[LMP]: Steam is there");
        }

        /// <summary>
        /// For a game that Steam started because the player clicked "Join game".
        /// </summary>
        public void JoinWhenReady(ulong friend) => _commandLineFriend = friend;

        /// <summary>
        /// Before the game ends and Steam with it.
        /// </summary>
        public void Stop()
        {
            _broken = true;
            if (Link == null) return;
            try
            {
                _guest?.Dispose();
                _formerGuest?.Dispose();
                _host?.Dispose();
                Link.Stop();
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Steam: {e}");
            }

            Link = null;
        }

        private void FollowSteam()
        {
            if (_broken) return;
            try
            {
                Look();
                if (Link != null)
                {
                    Link.Update();
                    LetFriendsIn();
                    WatchTunnel();
                }

                StartCommandLineJoin();
                GoOnJoining();
            }
            catch (Exception e)
            {
                // Without this an error of Steam would end the multiplayer game.
                LunaLog.LogError($"[LMP]: Steam does not work: {e}");
                _step = Step.Nothing;
                Stop();
            }
        }

        private void Look()
        {
            if (Time.realtimeSinceStartup < _nextLook) return;
            _nextLook = Time.realtimeSinceStartup + SecondsBetweenLooks;

            if (Link == null)
            {
                // An invitation can come while KSP still loads.
                var link = SteamManager.Initialized || HighLogic.LoadedScene == GameScenes.MAINMENU ? KspSteamLink.TryStart() : null;
                if (link != null) Use(link);
            }

            if (Link != null && MainSystem.ToolbarShowGui)
                Friends = Link.Friends().OrderByDescending(f => f.CanBeJoined).ThenBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        #endregion

        #region Friends who join us

        private void LetFriendsIn()
        {
            Rules.Guests = SettingsSystem.CurrentSettings.SteamGuests;
            Rules.Plays(MainSystem.NetworkState == ClientState.Running ? NetworkMain.ClientConnection.ServerConnection?.RemoteEndPoint : null,
                _throughFriend, SettingsSystem.ServerSettings.SteamOnlyThroughHost);

            if (_showsJoin != Rules.ShowsJoin)
            {
                _showsJoin = Rules.ShowsJoin;
                Link.ShowJoin(_showsJoin ? SteamJoinString.For(Link.Me) : null);
            }

            var needed = Rules.Server != null || Time.realtimeSinceStartup < _answerUntil;
            if (needed && _host == null)
            {
                var silence = Mathf.Clamp(SettingsSystem.CurrentSettings.TimeoutSeconds, 15, 120);
                _host = new SteamHost(Link, Rules, TimeSpan.FromSeconds(silence), Log);
            }
            else if (!needed && _host != null && _host.Guests == 0)
            {
                _host.Dispose();
                _host = null;
            }
        }

        private void Knocked(ulong player)
        {
            if (!Rules.MayAsk(player, Link.IsFriend(player))) return;
            _answerUntil = Time.realtimeSinceStartup + SecondsToAnswer;
            Link.Accept(player);
        }

        public void Invite(SteamFriend friend)
        {
            if (!Rules.CanInvite) return;
            Rules.Invite(friend.Id);
            var sent = Link.Invite(friend.Id, SteamJoinString.For(Link.Me));
            LunaScreenMsg.PostScreenMessage(string.Format(sent ? Text.Invited : Text.NotInvited, friend.Name), 5, ScreenMessageStyle.UPPER_CENTER);
        }

        #endregion

        #region We join a friend

        private static bool InGame => MainSystem.NetworkState > ClientState.Disconnected || HighLogic.LoadedScene >= GameScenes.SPACECENTER;

        private void JoinRequested(string joinString)
        {
            if (SteamJoinString.TryParse(joinString, out var friend)) Join(friend);
            else LunaLog.LogWarning("[LMP]: Steam wants to join something that is not a friend's game");
        }

        private void StartCommandLineJoin()
        {
            if (_commandLineFriend == null || HighLogic.LoadedScene != GameScenes.MAINMENU) return;
            var friend = _commandLineFriend.Value;
            _commandLineFriend = null;
            Join(friend);
        }

        public void Join(ulong friend)
        {
            if (Link == null || !Link.IsFriend(friend))
            {
                Say(Link == null ? WhyNoSteam : Text.NoFriend);
                return;
            }

            NeedsPassword = _quiet = false;
            if (InGame) AskPlayer(friend);
            else Begin(friend);
        }

        /// <summary>
        /// The same friend once more, with the password that the server wanted. If the friend is on another server now, that one does not get it.
        /// </summary>
        public void JoinAgain(string password)
        {
            _passwords[(_friend, _server)] = password;
            Join(_friend);
        }

        /// <summary>
        /// The server goes back or starts again, and the friend has to be there first. Called every few seconds until it works.
        /// </summary>
        private void ComeBack(ulong friend)
        {
            if (Joining || Link == null || InGame) return;
            _quiet = true;
            Begin(friend);
        }

        private void AskPlayer(ulong friend)
        {
            var name = Link.NameOf(friend);
            PopupDialog.DismissPopup("LmpSteamJoin");
            PopupDialog.SpawnPopupDialog(new Vector2(0.5f, 0.7f), new Vector2(0.5f, 0.7f),
                new MultiOptionDialog("LmpSteamJoin", string.Format(Text.Question, name), "Steam", HighLogic.UISkin,
                    new DialogGUIButton(Text.Join, () =>
                    {
                        Begin(friend);
                        LeaveGame(name);
                    }),
                    new DialogGUIButton(Text.Stay, () => { })),
                true, HighLogic.UISkin, false);
        }

        private void Begin(ulong friend)
        {
            _friend = friend;
            FriendName = Link.NameOf(friend);
            _step = Step.ReachMainMenu;
        }

        /// <summary>
        /// Saves a game without multiplayer first, like the button in KSP's own menu. Where that one is not there or grey, and in the editor with
        /// its unsaved craft, the player has to come to the main menu.
        /// </summary>
        private static void LeaveGame(string friendName)
        {
            var scene = HighLogic.LoadedScene;
            if (scene == GameScenes.EDITOR)
            {
                LunaScreenMsg.PostScreenMessage(string.Format(Text.LeaveFirst, friendName), 10, ScreenMessageStyle.UPPER_CENTER);
            }
            else if (MainSystem.NetworkState >= ClientState.Running)
            {
                MainSystem.Singleton.DisconnectFromGame();
            }
            else if (MainSystem.NetworkState > ClientState.Disconnected)
            {
                NetworkConnection.Disconnect(ConnectionProblems.Cancelled);
            }
            else if (scene == GameScenes.SPACECENTER || scene == GameScenes.TRACKSTATION || scene == GameScenes.FLIGHT && FlightGlobals.ClearToSave() == ClearToSaveStatus.CLEAR)
            {
                if (scene == GameScenes.FLIGHT) AccessTools.Method(typeof(FlightGlobals), "ClearpersistentIdDictionaries").Invoke(null, null);
                GamePersistence.SaveGame(HighLogic.CurrentGame.Updated(), "persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
                HighLogic.LoadScene(GameScenes.MAINMENU);
            }
            else
            {
                LunaScreenMsg.PostScreenMessage(string.Format(Text.LeaveFirst, friendName), 10, ScreenMessageStyle.UPPER_CENTER);
            }
        }

        public void CancelJoin()
        {
            if (MainSystem.NetworkState > ClientState.Disconnected) NetworkConnection.Disconnect(ConnectionProblems.Cancelled);
            _step = Step.Nothing;
            LeaveTunnel();
            MainSystem.Singleton.Status = "";
        }

        private void GoOnJoining()
        {
            switch (_step)
            {
                case Step.ReachMainMenu:
                    if (HighLogic.LoadedScene != GameScenes.MAINMENU || Time.timeSinceLevelLoad < 1 || MainSystem.NetworkState != ClientState.Disconnected) return;
                    LeaveTunnel();
                    _formerGuest?.Dispose(); // it would take the packets that are for the new one
                    _guest = new SteamGuest(Link, _friend, Patience, Log);
                    _step = Step.Ask;
                    MainSystem.Singleton.Status = string.Format(Text.Waiting, FriendName);
                    break;
                case Step.Ask when MainSystem.NetworkState != ClientState.Disconnected:
                    GiveUp(null); // the player joined another server meanwhile
                    break;
                case Step.Ask when _guest.State == SteamGuestState.Open && _guest.PublicServer != null:
                    Connect(Step.ConnectDirectly, _guest.PublicServer);
                    break;
                case Step.Ask when _guest.State == SteamGuestState.Open:
                    Connect(Step.ConnectThroughFriend, _guest.LocalEndPoint);
                    break;
                case Step.Ask when _guest.State != SteamGuestState.Asking:
                    GiveUp(_guest.State == SteamGuestState.Refused ? Reason(_guest.Refusal) : Text.NoAnswer);
                    break;
                case Step.ConnectDirectly:
                case Step.ConnectThroughFriend:
                    WatchAttempt();
                    break;
            }
        }

        private void Connect(Step step, IPEndPoint server)
        {
            _step = step;
            _throughFriend = step == Step.ConnectThroughFriend;
            _server = _guest.ServerNumber;
            _passwords.TryGetValue((_friend, _server), out var password);
            NetworkConnection.ConnectToServer(new[] { server }, password ?? "");
            var friend = _friend;
            if (_throughFriend) NetworkConnection.ConnectAgain = () => ComeBack(friend);
        }

        private void WatchAttempt()
        {
            if (MainSystem.NetworkState >= ClientState.Connected)
            {
                _step = Step.Nothing;
                if (!_throughFriend) LeaveTunnel();
            }
            else if (MainSystem.NetworkState == ClientState.Disconnected)
            {
                // A server that answers with a refusal would refuse on the other way too.
                var answered = ConnectionWords.Problem != ConnectionProblem.NoAnswer;
                if (!answered && _step == Step.ConnectDirectly && _guest.State == SteamGuestState.Open)
                {
                    Connect(Step.ConnectThroughFriend, _guest.LocalEndPoint);
                    return;
                }

                NeedsPassword = ConnectionWords.Problem == ConnectionProblem.WrongPassword;
                GiveUp(answered ? null : Text.ServerSilent);
            }
        }

        /// <param name="reason">Or null when the status already says it</param>
        private void GiveUp(string reason)
        {
            _step = Step.Nothing;
            LeaveTunnel();
            if (reason != null && !_quiet) Say(string.Format(reason, FriendName));
        }

        private static string Reason(SteamRefusal refusal)
        {
            switch (refusal)
            {
                case SteamRefusal.NotOnServer: return Text.NotOnServer;
                case SteamRefusal.OnlyThroughHost: return Text.OnlyThroughHost;
                case SteamRefusal.IsGuest: return Text.IsGuest;
                case SteamRefusal.Full: return Text.Full;
                default: return Text.OtherVersion;
            }
        }

        private void WatchTunnel()
        {
            if (!_throughFriend || Joining) return;

            if (MainSystem.NetworkState == ClientState.Disconnected)
            {
                LeaveTunnel();
            }
            else if (_guest.State == SteamGuestState.FriendLeft && MainSystem.NetworkState > ClientState.Disconnected)
            {
                var reason = string.Format(Text.FriendLeft, FriendName);
                LunaScreenMsg.PostScreenMessage(reason, 10, ScreenMessageStyle.UPPER_CENTER);
                NetworkConnection.Disconnect(reason);
            }
        }

        private void LeaveTunnel()
        {
            _throughFriend = false;
            if (_guest == null) return;
            _guest.Leave();
            _formerGuest = _guest;
            _guest = null;
        }

        private static void Say(string text)
        {
            MainSystem.Singleton.Status = text;
            LunaScreenMsg.PostScreenMessage(text, 10, ScreenMessageStyle.UPPER_CENTER);
        }

        private static void Log(string text) => LunaLog.Log($"[LMP]: {text}");

        #endregion
    }
}
