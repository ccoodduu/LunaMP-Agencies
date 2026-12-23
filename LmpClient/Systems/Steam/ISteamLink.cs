using LmpCommon.Steam;
using System;
using System.Collections.Generic;

namespace LmpClient.Systems.Steam
{
    public class SteamFriend
    {
        public ulong Id;
        public string Name;
        /// <summary>Plays on a server and lets friends join.</summary>
        public bool CanBeJoined;
    }

    /// <summary>
    /// What we need of Steam. The tests in the game have no Steam and use another one.
    /// </summary>
    public interface ISteamLink : ISteamPackets
    {
        ulong Me { get; }

        /// <summary>The player clicked "Join game" on a friend or accepted an invitation.</summary>
        event Action<string> JoinRequested;

        /// <summary>The first packet of another player. Steam delivers it after <see cref="Accept"/>.</summary>
        event Action<ulong> Knocked;

        event Action<ulong> Unreachable;

        void Accept(ulong player);

        /// <summary>Raises the events. Called every frame.</summary>
        void Update();

        void Stop();

        /// <param name="joinString">What a friend's game gets when they click "Join game", or null to hide it</param>
        void ShowJoin(string joinString);

        bool Invite(ulong friend, string joinString);

        /// <summary>The friends who are online.</summary>
        List<SteamFriend> Friends();

        string NameOf(ulong player);
    }
}
