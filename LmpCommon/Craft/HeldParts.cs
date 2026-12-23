using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Craft
{
    /// <summary>
    /// The parts that one player took off a common craft and still has. They come back when that player goes.
    /// </summary>
    public class HeldParts
    {
        private class PickedUp
        {
            /// <summary>The craft when the parts were still on it</summary>
            public string Craft;

            /// <summary>The held parts, each with its symmetry counterparts. KSP deletes those and makes them again when the part is placed.</summary>
            public Dictionary<string, string[]> Parts;
        }

        private readonly List<PickedUp> _pickedUp = new List<PickedUp>();

        public int Count => _pickedUp.Sum(p => p.Parts.Count);

        /// <param name="before">The common craft before the last change of this player</param>
        /// <param name="after">The common craft now</param>
        /// <param name="inHand">All parts that the player has beside the craft</param>
        public void Update(string before, string after, ICollection<string> inHand)
        {
            if (Count == 0 && inHand.Count == 0) return;

            var now = new CraftParts(CraftNode.Parse(after));
            foreach (var pickedUp in _pickedUp)
                foreach (var part in pickedUp.Parts.Keys.Where(id => !inHand.Contains(id) || now.Has(id)).ToList()) pickedUp.Parts.Remove(part);
            _pickedUp.RemoveAll(p => p.Parts.Count == 0);
            if (before == after) return;

            var old = new CraftParts(CraftNode.Parse(before));
            var taken = inHand.Distinct().Where(id => old.Has(id) && !now.Has(id)).ToDictionary(id => id,
                id => old.Nodes[id].All(CraftParts.Symmetry).Where(other => old.Has(other) && !now.Has(other)).ToArray());
            if (taken.Count > 0) _pickedUp.Add(new PickedUp { Craft = before, Parts = taken });
        }

        /// <summary>
        /// The craft with the held parts where they were. The last ones come first, because the others can have hung on them.
        /// </summary>
        public string PutBack(string craft)
        {
            foreach (var pickedUp in Enumerable.Reverse(_pickedUp))
                craft = CraftMerge.Merge(Without(pickedUp.Craft, pickedUp.Parts.SelectMany(p => p.Value.Concat(new[] { p.Key }))), pickedUp.Craft, craft);
            return craft;
        }

        private static string Without(string craft, IEnumerable<string> ids)
        {
            var node = CraftNode.Parse(craft);
            var parts = new CraftParts(node);
            var gone = new HashSet<string>(ids.SelectMany(parts.Branch));
            node.Nodes.RemoveAll(n => n.Name == CraftParts.Part && gone.Contains(n[CraftParts.Id]));
            foreach (var part in node.Nodes)
                part.Values.RemoveAll(v => (v.Key == CraftParts.Link || v.Key == CraftParts.Symmetry) && gone.Contains(v.Value));
            return node.ToString();
        }
    }
}
