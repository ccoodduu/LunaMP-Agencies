using System;
using System.Collections.Generic;
using System.Globalization;

namespace LmpCommon.Steam
{
    /// <summary>
    /// The text in a player's Steam presence and in an invitation, which Steam hands to the game of a friend who joins.
    /// </summary>
    public static class SteamJoinString
    {
        private const string Prefix = "LmpAgencies:steam:";

        /// <summary>Steam numbers the accounts of people from here. Groups and servers have other upper halves.</summary>
        private const ulong PersonalAccounts = 0x01100001;

        public static string For(ulong friend) => Prefix + friend.ToString(CultureInfo.InvariantCulture);

        public static bool TryParse(string text, out ulong friend)
        {
            friend = 0;
            text = text?.Trim();
            return text != null && text.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)
                && ulong.TryParse(text.Substring(Prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out friend)
                && friend >> 32 == PersonalAccounts;
        }

        /// <summary>
        /// Steam starts a game that is not running with the text on its command line.
        /// </summary>
        public static bool TryFind(IEnumerable<string> arguments, out ulong friend)
        {
            foreach (var argument in arguments)
            {
                if (TryParse(argument, out friend)) return true;
            }

            friend = 0;
            return false;
        }
    }
}
