using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Craft
{
    /// <summary>
    /// The parts of a craft and what hangs on what. A part is known by its name and number, for example mk1pod.v2_4294466236. The number stays
    /// the same in every game.
    /// </summary>
    internal class CraftParts
    {
        public const string Part = "PART", Id = "part", Link = "link", Symmetry = "sym", StackNode = "attN", SurfaceNode = "srfN";
        private const string Nobody = "Null_0";

        /// <summary>How a part hangs on its parent, without its place in the room</summary>
        private static readonly string[] AttachmentKeys = { "attPos", "attPos0", "attRot", "attRot0", "mir", "symMethod", "attm", SurfaceNode };

        /// <summary>In the order of the file</summary>
        public readonly List<string> Order = new List<string>();
        public readonly Dictionary<string, CraftNode> Nodes = new Dictionary<string, CraftNode>();
        private readonly Dictionary<string, string> _parents = new Dictionary<string, string>();

        /// <summary>
        /// The part that hangs on no other one. KSP mostly writes it first, but keeps the order when the player chooses another root.
        /// </summary>
        public string Root { get; }

        public CraftParts(CraftNode craft)
        {
            foreach (var part in craft.Nodes.Where(n => n.Name == Part))
            {
                var id = part[Id] ?? throw new FormatException("A part without a number");
                if (Nodes.ContainsKey(id)) throw new FormatException($"{id} is there twice");
                Order.Add(id);
                Nodes.Add(id, part);
                foreach (var child in part.All(Link)) _parents[child] = id;
            }

            Root = Order.FirstOrDefault(id => !_parents.ContainsKey(id));
        }

        public bool Has(string id) => Nodes.ContainsKey(id);

        /// <summary>Null for the root</summary>
        public string ParentOf(string id) => _parents.TryGetValue(id, out var parent) ? parent : null;

        public CraftPlace PlaceOf(string id) => CraftPlace.Of(Nodes[id]);

        /// <summary>The name of the node of one part where the other one is, or null</summary>
        public string NodeWith(string id, string other) =>
            Nodes[id].All(StackNode).Where(node => Occupant(node) == other).Select(NodeName).FirstOrDefault();

        /// <summary>The part on whose surface this one is, or null</summary>
        public string SurfaceOf(string id)
        {
            // srfAttach,fuelTank_4294392496,...
            var words = (Nodes.TryGetValue(id, out var part) ? part[SurfaceNode] : null)?.Split(',');
            return words == null || words.Length < 2 || words[1].Length == 0 ? null : words[1];
        }

        /// <summary>
        /// Whether the part hangs in the same way in both crafts. It does when the whole craft was moved.
        /// </summary>
        public bool HangsAsIn(CraftParts other, string id)
        {
            var parent = ParentOf(id);
            if (parent != other.ParentOf(id)) return false;
            if (parent == null || !Has(parent) || !other.Has(parent)) return PlaceOf(id).IsNear(other.PlaceOf(id));

            return NodeWith(id, parent) == other.NodeWith(id, parent) && NodeWith(parent, id) == other.NodeWith(parent, id) &&
                   AttachmentKeys.All(key => Nodes[id][key] == other.Nodes[id][key]) &&
                   other.PlaceOf(id).MovedAlong(other.PlaceOf(parent), PlaceOf(parent)).IsNear(PlaceOf(id));
        }

        /// <summary>The part and all that hangs on it</summary>
        public IEnumerable<string> Branch(string id)
        {
            var seen = new HashSet<string>();
            var next = new Stack<string>(new[] { id });
            while (next.Count > 0)
            {
                var part = next.Pop();
                if (!Has(part) || !seen.Add(part)) continue;
                yield return part;
                foreach (var child in Nodes[part].All(Link)) next.Push(child);
            }
        }

        public static bool IsAttachment(string key) => key == "pos" || key == "rot" || AttachmentKeys.Contains(key);

        // bottom,solidBooster.sm.v2_4294392496_0|-0.4|0_... or bottom,Null_0_0|-0.4|0_..., in old crafts without the place
        public static string NodeName(string node) => node.Substring(0, node.IndexOf(',') + 1).TrimEnd(',');

        public static string Occupant(string node)
        {
            var words = node.Substring(node.IndexOf(',') + 1).Split(new[] { '_' }, 3);
            return words.Length < 2 || words[0] == "Null" ? null : words[0] + "_" + words[1];
        }

        public static string WithOccupant(string node, string part)
        {
            var words = node.Substring(node.IndexOf(',') + 1).Split(new[] { '_' }, 3);
            return NodeName(node) + "," + (part ?? Nobody) + (words.Length < 3 ? string.Empty : "_" + words[2]);
        }
    }
}
