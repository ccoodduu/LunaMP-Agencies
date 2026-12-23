using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Craft
{
    /// <summary>
    /// Two players changed the same craft at the same moment. Puts what we changed on top of what the other one made of it, part by part.
    /// </summary>
    public static class CraftMerge
    {
        /// <param name="common">The craft before both changes, as our game saves it</param>
        /// <param name="mine">The craft with our changes</param>
        /// <param name="theirs">The craft with the changes of the other player</param>
        public static string Merge(string common, string mine, string theirs) =>
            Merge(CraftNode.Parse(common), CraftNode.Parse(mine), CraftNode.Parse(theirs)).ToString();

        private static CraftNode Merge(CraftNode common, CraftNode mine, CraftNode theirs)
        {
            // Two new roots at once cannot be combined without a loss of parts.
            if (Root(mine) != Root(common) && Root(theirs) != Root(common) && Root(mine) != Root(theirs)) return theirs;

            var before = Parts(common);
            var ours = Parts(mine);
            var other = Parts(theirs);
            var parents = MergeParents(ParentsOf(common), ParentsOf(mine), ParentsOf(theirs));

            var parts = new Dictionary<string, CraftNode>();
            foreach (var part in other)
            {
                before.TryGetValue(part.Key, out var old);
                if (ours.TryGetValue(part.Key, out var our)) parts[part.Key] = old == null ? our : MergePart(old, our, part.Value);
                else if (old == null) parts[part.Key] = part.Value;
            }

            foreach (var part in ours.Where(p => !other.ContainsKey(p.Key) && !before.ContainsKey(p.Key))) parts[part.Key] = part.Value;

            var merged = new CraftNode { Name = theirs.Name, Values = MergeValues(common.Values, mine.Values, theirs.Values) };
            merged.Nodes.AddRange(theirs.Nodes.Where(n => n.Name != Part));
            merged.Nodes.AddRange(Connected(Root(mine) != Root(common) ? Root(mine) : Root(theirs), parts, parents, Places(ours), Places(other)));
            return merged;
        }

        private const string Part = "PART", Link = "link", Symmetry = "sym", StackNode = "attN", SurfaceNode = "srfN";

        /// <summary>For example mk1pod.v2_4294466236. KSP writes no underscore in the name of a part.</summary>
        private static string Id(CraftNode part) => part["part"] ?? throw new FormatException("A part without a number");

        private static Dictionary<string, CraftNode> Parts(CraftNode craft)
        {
            var parts = new Dictionary<string, CraftNode>();
            foreach (var part in craft.Nodes.Where(n => n.Name == Part)) parts[Id(part)] = part;
            return parts;
        }

        /// <summary>KSP takes the first part as the root.</summary>
        private static string Root(CraftNode craft) => craft.Nodes.Where(n => n.Name == Part).Select(Id).FirstOrDefault();

        private static Dictionary<string, string> ParentsOf(CraftNode craft)
        {
            var parents = new Dictionary<string, string>();
            foreach (var part in craft.Nodes.Where(n => n.Name == Part))
                foreach (var child in part.All(Link)) parents[child] = Id(part);
            return parents;
        }

        /// <summary>
        /// Both players can put the same part on different ones. It hangs on one part only.
        /// </summary>
        private static Dictionary<string, string> MergeParents(Dictionary<string, string> common, Dictionary<string, string> mine, Dictionary<string, string> theirs)
        {
            string Of(Dictionary<string, string> parents, string part) => parents.TryGetValue(part, out var parent) ? parent : null;
            return mine.Keys.Union(theirs.Keys).ToDictionary(part => part, part => Of(mine, part) != Of(common, part) && Of(mine, part) != null || Of(theirs, part) == null
                ? Of(mine, part) : Of(theirs, part));
        }

        /// <summary>
        /// The parts that still hang on the root, without the connections to others. A part that somebody put on one that the other player
        /// took away goes with it.
        /// </summary>
        private static List<CraftNode> Connected(string root, Dictionary<string, CraftNode> parts, Dictionary<string, string> parents,
            Dictionary<string, CraftPlace> mine, Dictionary<string, CraftPlace> theirs)
        {
            var children = parents.Where(p => p.Value != null && p.Key != root && parts.ContainsKey(p.Key)).ToLookup(p => p.Value, p => p.Key);
            var order = new List<string>();
            var next = new Stack<string>();
            if (root != null && parts.ContainsKey(root)) next.Push(root);
            while (next.Count > 0)
            {
                var id = next.Pop();
                var part = parts[id];
                order.Add(id);

                var links = part.All(Link).Where(children[id].Contains).Distinct().ToList();
                links.AddRange(children[id].Except(links));
                part.Values.RemoveAll(v => v.Key == Link && !links.Contains(v.Value));
                foreach (var child in links.Except(part.All(Link)).ToList()) part.Values.Add(new KeyValuePair<string, string>(Link, child));
                foreach (var child in Enumerable.Reverse(links))
                {
                    next.Push(child);
                    Follow(parts[child], part, mine, theirs);
                }
            }

            var present = new HashSet<string>(order);
            foreach (var id in order)
            {
                bool IsNeighbour(string other) => present.Contains(other) &&
                                                  (parents.TryGetValue(id, out var up) && up == other || parents.TryGetValue(other, out var down) && down == id);
                parts[id].Values = parts[id].Values.Select(v => WithoutMissing(v, present, IsNeighbour)).Where(v => v.Key != null).ToList();
            }

            return order.Select(id => parts[id]).ToList();
        }

        /// <summary>
        /// KSP saves where a part is in the room, not where on its parent. When one player moved the parent and the other one put this part on
        /// it, the part goes along.
        /// </summary>
        private static void Follow(CraftNode part, CraftNode parent, Dictionary<string, CraftPlace> mine, Dictionary<string, CraftPlace> theirs)
        {
            var place = CraftPlace.Of(part);
            var source = mine.TryGetValue(Id(part), out var our) && our.Equals(place) ? mine : theirs;
            var newParent = CraftPlace.Of(parent);
            if (!source.TryGetValue(Id(parent), out var oldParent) || oldParent.Equals(newParent)) return;

            var moved = place.MovedAlong(oldParent, newParent);
            Set(part, "pos", moved.Position);
            Set(part, "rot", moved.Rotation);
        }

        private static Dictionary<string, CraftPlace> Places(Dictionary<string, CraftNode> parts) => parts.ToDictionary(p => p.Key, p => CraftPlace.Of(p.Value));

        private static void Set(CraftNode part, string key, string value)
        {
            var index = part.Values.FindIndex(v => v.Key == key);
            if (index >= 0) part.Values[index] = new KeyValuePair<string, string>(key, value);
        }

        private static KeyValuePair<string, string> WithoutMissing(KeyValuePair<string, string> value, HashSet<string> present, Func<string, bool> isNeighbour)
        {
            switch (value.Key)
            {
                case Link:
                case Symmetry:
                    return present.Contains(value.Value) ? value : default(KeyValuePair<string, string>);
                case SurfaceNode:
                    var surface = value.Value.Split(',');
                    return surface.Length < 2 || surface[1].Length == 0 || isNeighbour(surface[1]) ? value : default(KeyValuePair<string, string>);
                case StackNode:
                    // bottom,solidBooster.sm.v2_4294392496_0|-0.4|0_... or bottom,Null_0_0|-0.4|0_...
                    var comma = value.Value.IndexOf(',');
                    var words = value.Value.Substring(comma + 1).Split('_');
                    if (words.Length < 3 || words[0] == "Null" || isNeighbour(words[0] + "_" + words[1])) return value;
                    words[0] = "Null";
                    words[1] = "0";
                    return new KeyValuePair<string, string>(StackNode, value.Value.Substring(0, comma + 1) + string.Join("_", words));
                default:
                    return value;
            }
        }

        private static CraftNode MergePart(CraftNode common, CraftNode mine, CraftNode theirs) => new CraftNode
        {
            Name = Part,
            Values = MergeValues(common.Values, mine.Values, theirs.Values),
            Nodes = MergeLists(common.Nodes, mine.Nodes, theirs.Nodes, NodeKeys, (a, b) => a.ToString() == b.ToString())
        };

        private static List<KeyValuePair<string, string>> MergeValues(List<KeyValuePair<string, string>> common, List<KeyValuePair<string, string>> mine,
            List<KeyValuePair<string, string>> theirs) => MergeLists(common, mine, theirs, ValueKeys, (a, b) => a.Value == b.Value);

        /// <summary>
        /// What we changed since the common state is as we have it, everything else as the other player has it.
        /// </summary>
        private static List<T> MergeLists<T>(List<T> common, List<T> mine, List<T> theirs, Func<List<T>, List<string>> keysOf, Func<T, T, bool> same)
        {
            Dictionary<string, T> ByKey(List<T> list) => keysOf(list).Zip(list, (key, item) => new { key, item }).ToDictionary(x => x.key, x => x.item);
            var before = ByKey(common);
            var ours = ByKey(mine);
            var others = ByKey(theirs);

            var merged = new List<T>();
            foreach (var key in keysOf(theirs))
            {
                var wasThere = before.TryGetValue(key, out var old);
                if (ours.TryGetValue(key, out var our)) merged.Add(wasThere && same(old, our) ? others[key] : our);
                else if (!wasThere) merged.Add(others[key]);
            }

            foreach (var key in keysOf(mine).Where(k => !others.ContainsKey(k)))
                if (!before.TryGetValue(key, out var old) || !same(old, ours[key])) merged.Add(ours[key]);
            return merged;
        }

        /// <summary>
        /// A connection is there or not; a node of a part has a name; everything else with the same name is told apart by its order.
        /// </summary>
        private static List<string> ValueKeys(List<KeyValuePair<string, string>> values) => Numbered(values.Select(v =>
            v.Key == Link || v.Key == Symmetry ? v.Key + " " + v.Value :
            v.Key == StackNode ? v.Key + " " + v.Value.Split(',')[0] : v.Key));

        private static List<string> NodeKeys(List<CraftNode> nodes) => Numbered(nodes.Select(n => n.Name + " " + n["name"]));

        private static List<string> Numbered(IEnumerable<string> names)
        {
            var counts = new Dictionary<string, int>();
            return names.Select(name =>
            {
                counts.TryGetValue(name, out var count);
                counts[name] = count + 1;
                return name + " #" + count;
            }).ToList();
        }
    }
}
