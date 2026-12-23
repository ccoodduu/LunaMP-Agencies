using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Aboard
{
    /// <summary>
    /// Which kerbal aboard a vessel a player is.
    /// </summary>
    public static class AvatarPolicy
    {
        /// <summary>
        /// The kerbal the player should be: the current one while it is aboard, else the one that the player was last, else one that
        /// no other player comes back to, else the first that nobody has. Null when there is none.
        /// </summary>
        public static string Choose(IEnumerable<string> crew, string current, string player, Func<string, string> playerOf, AvatarMemory memory)
        {
            var free = crew.Where(k => IsFreeFor(k, player, playerOf)).ToList();
            return free.Contains(current) ? current
                : memory.KerbalsOf(player).FirstOrDefault(free.Contains) ?? free.FirstOrDefault(k => memory.PlayerOf(k) == null) ?? free.FirstOrDefault();
        }

        /// <summary>
        /// The next kerbal in the seat order that the player can be. The current one when there is no other.
        /// </summary>
        public static string Next(IEnumerable<string> crew, string current, string player, Func<string, string> playerOf)
        {
            var all = crew.ToList();
            var start = all.IndexOf(current) + 1;
            return all.Skip(start).Concat(all.Take(start)).FirstOrDefault(k => IsFreeFor(k, player, playerOf));
        }

        public static bool IsFreeFor(string kerbal, string player, Func<string, string> playerOf)
        {
            var owner = playerOf(kerbal);
            return owner == null || owner == player;
        }
    }
}
