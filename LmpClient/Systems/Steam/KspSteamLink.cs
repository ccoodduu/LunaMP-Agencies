using LmpCommon.Steam;
using Microsoft.Win32;
using Steamworks;
using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace LmpClient.Systems.Steam
{
    /// <summary>
    /// Steam through the library that comes with KSP.
    /// </summary>
    internal sealed class KspSteamLink : ISteamLink
    {
        private const uint KspAppId = 220200;

        private static (int Process, int User) _tried;

        private readonly bool _startedHere;
        private readonly List<object> _callbacks = new List<object>();

        public event Action<string> JoinRequested;
        public event Action<ulong> Knocked;
        public event Action<ulong> Unreachable;

        private KspSteamLink(bool startedHere)
        {
            _startedHere = startedHere;
            _callbacks.Add(Steamworks.Callback<GameRichPresenceJoinRequested_t>.Create(r => JoinRequested?.Invoke(r.m_rgchConnect)));
            _callbacks.Add(Steamworks.Callback<P2PSessionRequest_t>.Create(r => Knocked?.Invoke(r.m_steamIDRemote.m_SteamID)));
            _callbacks.Add(Steamworks.Callback<P2PSessionConnectFail_t>.Create(r =>
            {
                // A friend whose game loads a scene is only late.
                if (r.m_eP2PSessionError != (byte)EP2PSessionError.k_EP2PSessionErrorTimeout) Unreachable?.Invoke(r.m_steamIDRemote.m_SteamID);
            }));
        }

        /// <summary>Steam runs, but refuses, for example because this account does not have KSP.</summary>
        public static bool Refused { get; private set; }

        /// <summary>
        /// Answers null when Steam does not run, nobody is logged in, or it refuses.
        /// </summary>
        public static ISteamLink TryStart()
        {
            if (SteamManager.Initialized) return new KspSteamLink(false);

            // KSP leaves Steam alone in a copy outside the Steam folder.
            var steam = RunningSteam();
            if (steam == _tried) return null;

            _tried = steam;
            Refused = false;
            if (steam.Process == 0 || steam.User == 0) return null;

            Environment.SetEnvironmentVariable("SteamAppId", KspAppId.ToString());
            if (Packsize.Test() && DllCheck.Test() && SteamAPI.Init()) return new KspSteamLink(true);

            LunaLog.LogWarning("[LMP]: Steam runs, but does not start for this game");
            Refused = true;
            return null;
        }

        /// <summary>
        /// Zeros without Steam, and no user until somebody is logged in. Windows only, where Steam writes it down.
        /// </summary>
        private static (int Process, int User) RunningSteam()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\ActiveProcess"))
            {
                if (!(key?.GetValue("pid") is int process) || process == 0) return default((int, int));
                try
                {
                    using (Process.GetProcessById(process)) return (process, key.GetValue("ActiveUser") as int? ?? 0);
                }
                catch (ArgumentException)
                {
                    return default((int, int));
                }
            }
        }

        public ulong Me => SteamUser.GetSteamID().m_SteamID;

        public void Update()
        {
            if (_startedHere) SteamAPI.RunCallbacks();
        }

        public void Stop()
        {
            ShowJoin(null);
            if (_startedHere) SteamAPI.Shutdown();
        }

        public void ShowJoin(string joinString)
        {
            SteamFriends.SetRichPresence("connect", joinString ?? "");
            SteamFriends.SetRichPresence("status", joinString == null ? "" : "Luna Multiplayer");
        }

        public bool Invite(ulong friend, string joinString) => SteamFriends.InviteUserToGame(new CSteamID(friend), joinString);

        public List<SteamFriend> Friends()
        {
            var friends = new List<SteamFriend>();
            for (var i = SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagImmediate) - 1; i >= 0; i--)
            {
                var id = SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagImmediate);
                if (SteamFriends.GetFriendPersonaState(id) == EPersonaState.k_EPersonaStateOffline) continue;

                friends.Add(new SteamFriend
                {
                    Id = id.m_SteamID,
                    Name = NameOf(id.m_SteamID),
                    CanBeJoined = SteamFriends.GetFriendGamePlayed(id, out var game) && game.m_gameID.AppID().m_AppId == KspAppId
                                  && SteamJoinString.TryParse(SteamFriends.GetFriendRichPresence(id, "connect"), out var host) && host == id.m_SteamID
                });
            }

            return friends;
        }

        public string NameOf(ulong player) => SteamFriends.GetFriendPersonaName(new CSteamID(player));

        public bool IsFriend(ulong player) => SteamFriends.HasFriend(new CSteamID(player), EFriendFlags.k_EFriendFlagImmediate);

        public void Accept(ulong player) => SteamNetworking.AcceptP2PSessionWithUser(new CSteamID(player));

        public void Send(ulong player, byte[] data, int length, bool reliable, int channel) => SteamNetworking.SendP2PPacket(new CSteamID(player), data,
            (uint)length, reliable ? EP2PSend.k_EP2PSendReliable : EP2PSend.k_EP2PSendUnreliable, channel);

        public bool TryReceive(byte[] buffer, int channel, out int length, out ulong player)
        {
            length = 0;
            player = 0;
            if (!SteamNetworking.IsP2PPacketAvailable(out _, channel))
            {
                // Steam keeps memory for each thread that calls it.
                SteamAPI.ReleaseCurrentThreadMemory();
                return false;
            }

            if (!SteamNetworking.ReadP2PPacket(buffer, (uint)buffer.Length, out var size, out var sender, channel)) return false;
            length = (int)size;
            player = sender.m_SteamID;
            return true;
        }

        public void Close(ulong player, int channel) => SteamNetworking.CloseP2PChannelWithUser(new CSteamID(player), channel);
    }
}
