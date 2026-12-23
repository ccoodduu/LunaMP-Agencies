using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Craft
{
    /// <summary>
    /// What one player knows of a craft that several build. It decides what to send and what to load, and forgets no change of either side.
    /// Every game saves the same craft a little differently, and without the settings of mods that it does not have. So we never pass on what
    /// our game saved, but put our changes into the text that we received.
    /// </summary>
    public class CraftSession
    {
        private const int MaxUndo = 32;

        private struct Change
        {
            public string Before, After;
        }

        /// <summary>The craft with our number</summary>
        private string _common;

        /// <summary>The same craft, as our game saves it</summary>
        private string _commonAsSaved;

        /// <summary>Our change that the server has not numbered yet</summary>
        private string _sent;
        private string _sentAsSaved;

        /// <summary>The newest craft of another player that our game does not show yet</summary>
        private string _received;

        /// <summary>What our game showed when we last looked</summary>
        private string _shown;

        /// <summary>What our game loads now, and the craft of the others in it</summary>
        private string _loading;
        private string _loadingFrom;

        private readonly List<Change> _ownChanges = new List<Change>();

        /// <summary>All parts that were ever on the common craft, as they were there last</summary>
        private readonly Dictionary<string, CraftNode> _known = new Dictionary<string, CraftNode>();

        /// <summary>
        /// New counterparts of our game, and the part on the common craft that they are copies of. A copy can be copied again before we send it.
        /// </summary>
        private readonly Dictionary<string, string> _origins = new Dictionary<string, string>();

        /// <summary>Zero before the server has answered</summary>
        public int Number { get; private set; }

        public bool HasNews => _received != null;

        private CraftSession() { }

        public static CraftSession Opened(string craft) => new CraftSession { _sent = craft, _sentAsSaved = craft, _shown = craft };

        public static CraftSession Joined() => new CraftSession();

        private void SetCommon(string craft, string asSaved)
        {
            _common = craft;
            _commonAsSaved = asSaved;
            foreach (var part in CraftNode.Parse(craft).Nodes.Where(n => n.Name == CraftParts.Part)) _known[part[CraftParts.Id]] = part;
        }

        /// <summary>
        /// The player has changed something. Each call is one step for undo.
        /// </summary>
        public void Observe(string craft)
        {
            if (_shown == null || craft == _shown || !CraftCheck.HasParts(craft)) return;
            _ownChanges.Add(new Change { Before = _shown, After = craft });
            if (_ownChanges.Count > MaxUndo) _ownChanges.RemoveAt(0);
            _shown = craft;
            foreach (var part in CraftNode.Parse(craft).Nodes.Where(n => n.Name == CraftParts.Part && OriginOf(n[CraftParts.Id]) == null))
                if (part.All(CraftParts.Symmetry).Select(OriginOf).FirstOrDefault(id => id != null) is string origin) _origins[part[CraftParts.Id]] = origin;
        }

        private string OriginOf(string id) => _known.ContainsKey(id) ? id : _origins.TryGetValue(id, out var origin) ? origin : null;

        /// <summary>
        /// Our change to send now, based on <see cref="Number"/>, or null. One change is under way at a time, so a slow connection skips the
        /// states in between.
        /// </summary>
        public string TakeChange(string craft)
        {
            Observe(craft);
            if (Number == 0 || _sent != null || HasNews || craft == _commonAsSaved || !CraftCheck.HasParts(craft)) return null;

            var changed = WithForeignModules(CraftMerge.Merge(_commonAsSaved, craft, _common));
            if (CraftNode.Parse(changed).ToString() == CraftNode.Parse(_common).ToString())
            {
                _commonAsSaved = craft;
                return null;
            }

            _sentAsSaved = craft;
            return _sent = changed;
        }

        /// <summary>
        /// A part that was gone and comes back comes from our game, without the settings of mods that it does not have. So does the new
        /// counterpart that KSP makes of a part with symmetry.
        /// </summary>
        private string WithForeignModules(string changed)
        {
            var craft = CraftNode.Parse(changed);
            var parts = new CraftParts(craft);
            var common = new CraftParts(CraftNode.Parse(_common));
            foreach (var id in parts.Order.Where(id => !common.Has(id)))
                if (OriginOf(id) is string origin) parts.Nodes[id].Nodes = CraftMerge.WithForeignModules(parts.Nodes[id].Nodes, _known[origin].Nodes);
            return craft.ToString();
        }

        /// <summary>Those of the parts that were on the common craft</summary>
        public string[] TakenOff(IEnumerable<string> parts) => parts.Where(_known.ContainsKey).ToArray();

        public void Receive(int number, bool isOwn, string craft)
        {
            if (number <= Number) return;
            Number = number;
            if (isOwn && _sent != null) SetCommon(_sent, _sentAsSaved);
            else _received = craft;
            _sent = null;
        }

        /// <summary>
        /// The craft to load: the news with the changes on top that we made in the meantime.
        /// </summary>
        /// <param name="withoutPlace">Our new parts that are not in it, see <see cref="CraftMerge.WithoutPlace"/></param>
        /// <param name="gone">See <see cref="CraftMerge.Gone"/></param>
        public string TakeNews(string craft, out IReadOnlyList<string> withoutPlace, out IReadOnlyList<string> gone)
        {
            Observe(craft);
            withoutPlace = gone = new string[0];
            _loading = _loadingFrom = _received;
            _received = null;
            if (_commonAsSaved == null || !CraftCheck.HasParts(craft)) return _loading;

            var merge = new CraftMerge(_commonAsSaved, craft, _loadingFrom);
            withoutPlace = merge.WithoutPlace;
            gone = merge.Gone;
            return _loading = merge.Craft;
        }

        /// <summary>
        /// The craft to load to take back our last change, or null. Changes of others stay.
        /// </summary>
        /// <param name="inHand">The parts that the player has beside the craft. They do not come back into it.</param>
        public string Undo(string craft, ICollection<string> inHand)
        {
            Observe(craft);
            if (_ownChanges.Count == 0 || HasNews) return null;

            var last = _ownChanges[_ownChanges.Count - 1];
            var after = new CraftParts(CraftNode.Parse(last.After));
            if (CraftNode.Parse(last.Before).Nodes.Select(n => n[CraftParts.Id]).Any(id => inHand.Contains(id) && !after.Has(id))) return null;

            var undone = CraftMerge.Merge(last.After, last.Before, craft);
            if (CraftCheck.FindFault(undone, _ => true) != null) return null;

            _ownChanges.RemoveAt(_ownChanges.Count - 1);
            _loadingFrom = null;
            return _loading = undone;
        }

        /// <summary>
        /// Our game has loaded the craft and saves it with small differences. Those are not changes of ours.
        /// </summary>
        public void Loaded(string craft)
        {
            if (_loadingFrom != null) SetCommon(_loadingFrom, _loadingFrom);
            _commonAsSaved = CraftMerge.Merge(_loading, craft, _commonAsSaved ?? _loading);
            _loading = craft;
            _shown = craft;
        }

        /// <summary>
        /// The parts have started, a few frames after <see cref="Loaded"/>, and the player has done nothing in between.
        /// </summary>
        public void Settled(string craft)
        {
            if (_sent != null || craft == _shown) return;
            _commonAsSaved = CraftMerge.Merge(_shown, craft, _commonAsSaved);
            _shown = craft;
        }
    }
}
