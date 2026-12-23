using System.Linq;

namespace LmpCommon.Craft
{
    /// <summary>
    /// What one player knows of a craft that several build. It decides what to send and what to load, and forgets no change of either side.
    /// All crafts are the text that the game saves.
    /// </summary>
    public class CraftSession
    {
        /// <summary>The craft with our number, as our game saves it</summary>
        private string _common;

        /// <summary>Our change that the server has not numbered yet</summary>
        private string _sent;

        /// <summary>The newest craft of another player that our game does not show yet</summary>
        private string _received;

        private string _loading;
        private string _loadingFrom;

        /// <summary>Zero before the server has answered</summary>
        public int Number { get; private set; }

        public bool HasNews => _received != null;

        private CraftSession() { }

        public static CraftSession Opened(string craft) => new CraftSession { _sent = craft };

        public static CraftSession Joined() => new CraftSession();

        /// <summary>
        /// Our change to send now, based on <see cref="Number"/>, or null. One change is under way at a time, so a slow connection skips the
        /// states in between.
        /// </summary>
        public string Changed(string craft)
        {
            if (Number == 0 || _sent != null || HasNews || _loading != null || craft == _common || !HasParts(craft)) return null;
            return _sent = craft;
        }

        public void Receive(int number, bool isOwn, string craft)
        {
            if (number <= Number) return;
            Number = number;
            if (isOwn && _sent != null) _common = _sent;
            else _received = craft;
            _sent = null;
        }

        /// <summary>
        /// The craft to load: the news with the changes on top that we made in the meantime.
        /// </summary>
        public string TakeNews(string craft)
        {
            _loadingFrom = _received;
            _received = null;
            _loading = _loadingFrom;
            if (_common == null || craft == _common || !HasParts(craft)) return _loading;

            var merged = CraftMerge.Merge(_common, craft, _loadingFrom);
            if (HasParts(merged)) _loading = merged;
            return _loading;
        }

        /// <summary>
        /// Our game has loaded the craft and saves it with small differences. Those are not changes of ours.
        /// </summary>
        public void Loaded(string craft)
        {
            _common = _loading == _loadingFrom ? craft : CraftMerge.Merge(_loading, craft, _loadingFrom);
            _loading = null;
        }

        private static bool HasParts(string craft) => CraftNode.Parse(craft).Nodes.Any(n => n.Name == "PART");
    }
}
