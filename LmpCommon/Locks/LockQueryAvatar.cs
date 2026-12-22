using System.Linq;

namespace LmpCommon.Locks
{
    /// <summary>
    /// Class that retrieve locks specific for avatar locks
    /// </summary>
    public partial class LockQuery
    {
        /// <summary>
        /// The player who is the given kerbal, otherwise null
        /// </summary>
        public string GetAvatarPlayer(string kerbalName)
        {
            return LockStore.AvatarLocks.TryGetValue(kerbalName, out var avatarLock) ? avatarLock.PlayerName : null;
        }

        /// <summary>
        /// The kerbal that the given player is, otherwise null
        /// </summary>
        public string GetAvatarKerbal(string playerName)
        {
            return LockStore.AvatarLocks.Values.FirstOrDefault(l => l.PlayerName == playerName)?.KerbalName;
        }
    }
}
