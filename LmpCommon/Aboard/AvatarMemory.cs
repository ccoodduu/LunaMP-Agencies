using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Aboard
{
    /// <summary>
    /// Which player was which kerbal last. A kerbal belongs to one player only: the last one.
    /// </summary>
    public class AvatarMemory
    {
        public const int MaxKerbals = 1000;

        private readonly List<KeyValuePair<string, string>> _playerByKerbal = new List<KeyValuePair<string, string>>();

        /// <summary>
        /// Kerbal and player, the newest at the end
        /// </summary>
        public IReadOnlyList<KeyValuePair<string, string>> All => _playerByKerbal;

        public void Remember(string kerbal, string player)
        {
            _playerByKerbal.RemoveAll(p => p.Key == kerbal);
            _playerByKerbal.Add(new KeyValuePair<string, string>(kerbal, player));
            if (_playerByKerbal.Count > MaxKerbals) _playerByKerbal.RemoveAt(0);
        }

        public string PlayerOf(string kerbal) => _playerByKerbal.FirstOrDefault(p => p.Key == kerbal).Value;

        /// <summary>
        /// The newest first
        /// </summary>
        public IEnumerable<string> KerbalsOf(string player) => _playerByKerbal.Where(p => p.Value == player).Select(p => p.Key).Reverse();

        public void Clear() => _playerByKerbal.Clear();
    }
}
