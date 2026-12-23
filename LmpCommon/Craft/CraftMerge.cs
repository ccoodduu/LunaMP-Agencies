using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Craft
{
    /// <summary>
    /// Two players changed the same craft at the same moment. Puts what we changed on top of what the other one made of it, part by part.
    /// How a part hangs on another one (parent, node and place) is one value, for the part and its symmetry counterparts together. So are the
    /// stages of the whole craft.
    /// </summary>
    public class CraftMerge
    {
        private static readonly string[] StageKeys = { "istg", "dstg", "sidx", "sqor", "sepI" };

        private readonly CraftParts _before, _mine, _theirs;

        /// <summary>The craft from which the merged one takes how a part hangs. Has no entry for a part that is gone.</summary>
        private readonly Dictionary<string, CraftParts> _source = new Dictionary<string, CraftParts>();
        private readonly string _root;

        /// <summary>
        /// A part with its symmetry counterparts. When a player picks up one of them, KSP deletes the others, and makes new ones with new numbers
        /// for the new place. So one player decides for all of them.
        /// </summary>
        private class Family
        {
            /// <summary>Those that both players know. One of them can be new to our game when it has not shown the last few changes.</summary>
            public readonly List<string> Shared = new List<string>();

            /// <summary>The craft that decides, or null when a player has removed the parts</summary>
            public CraftParts Winner;
        }

        /// <summary>By each shared part</summary>
        private readonly Dictionary<string, Family> _families = new Dictionary<string, Family>();

        /// <summary>The merged craft</summary>
        public string Craft { get; }

        /// <summary>
        /// New parts of ours without a place in the merged craft, because the other player was faster at the same node or took away what they
        /// hang on. Each stands for the branch that begins with it. Those farthest from the root come first: one can hang on another, with old parts in between.
        /// </summary>
        public IReadOnlyList<string> WithoutPlace { get; } = new string[0];

        /// <summary>
        /// Parts on our craft that the other player removed, or that stand elsewhere now with new counterparts. One can hang on a part without a
        /// place, and must not stay in the hand with it.
        /// </summary>
        public IReadOnlyList<string> Gone { get; } = new string[0];

        /// <param name="common">The craft before both changes, as our game saves it</param>
        /// <param name="mine">The craft with our changes, as our game saves it</param>
        /// <param name="theirs">The craft with the changes of the other player</param>
        public static string Merge(string common, string mine, string theirs) => new CraftMerge(common, mine, theirs).Craft;

        public CraftMerge(string common, string mine, string theirs)
        {
            Craft = theirs;
            if (common == mine) return;

            CraftNode before = CraftNode.Parse(common), ours = CraftNode.Parse(mine), others = CraftNode.Parse(theirs);
            _before = new CraftParts(before);
            _mine = new CraftParts(ours);
            _theirs = new CraftParts(others);
            foreach (var id in _theirs.Order.Union(_mine.Order).Where(id => !IsShared(id))) _source[id] = _mine.Has(id) ? _mine : _theirs;
            FindFamilies();
            foreach (var family in _families.Values.Distinct()) Decide(family, WinnerOf(family));

            var newRoot = _mine.Root != _before.Root;
            _root = newRoot ? _mine.Root : _theirs.Root;
            if (_root == null || !_source.ContainsKey(_root) || newRoot && _theirs.Root != _before.Root && _mine.Root != _theirs.Root)
            {
                // Two new roots turn the same connections around in two ways. Ours counts for nothing, so that no part is lost.
                WithoutPlace = OuterParts(_mine.Order.Where(IsOnlyOurs));
                return;
            }

            var withoutPlace = new HashSet<string>();
            while (FreeOneNode(withoutPlace) || ConnectOne()) { }
            var connected = Connected();
            var twins = new HashSet<string>(_families.Values.Distinct().SelectMany(family => TwinsOf(family, _mine)));
            withoutPlace.UnionWith(_mine.Order.Where(id => IsOnlyOurs(id) && !connected.Contains(id) && !twins.Contains(id)));
            WithoutPlace = OuterParts(withoutPlace);
            Gone = _families.Values.Distinct().Where(f => f.Winner != _mine).SelectMany(f => f.Shared.Where(_mine.Has).Concat(TwinsOf(f, _mine)))
                .Where(id => !connected.Contains(id)).ToList();

            var merged = new CraftNode { Name = others.Name, Values = MergeValues(before.Values, ours.Values, others.Values) };
            merged.Nodes.AddRange(others.Nodes.Where(n => n.Name != CraftParts.Part));
            merged.Nodes.AddRange(BuildParts(connected));
            Craft = merged.ToString();
        }

        /// <summary>Those of our parts whose parent is not one of them</summary>
        private IReadOnlyList<string> OuterParts(IEnumerable<string> parts)
        {
            var all = new HashSet<string>(parts);
            int Depth(string id) => _mine.ParentOf(id) is string parent ? Depth(parent) + 1 : 0;
            return _mine.Order.Where(id => all.Contains(id) && !all.Contains(_mine.ParentOf(id) ?? string.Empty)).OrderByDescending(Depth).ToList();
        }

        private bool IsOnlyOurs(string id) => !_before.Has(id) && !_theirs.Has(id);

        private string ParentOf(string id) => id == _root ? null : _source[id].ParentOf(id);

        #region Families

        private bool IsShared(string id) => _before.Has(id) || _mine.Has(id) && _theirs.Has(id);

        private void FindFamilies()
        {
            foreach (var first in _before.Order.Concat(_theirs.Order).Where(id => IsShared(id) && !_families.ContainsKey(id)))
            {
                var family = new Family();
                var next = new Stack<string>(new[] { first });
                while (next.Count > 0)
                {
                    var id = next.Pop();
                    if (!IsShared(id) || _families.ContainsKey(id)) continue;
                    _families.Add(id, family);
                    family.Shared.Add(id);
                    foreach (var craft in new[] { _before, _mine, _theirs }.Where(c => c.Has(id)))
                        foreach (var other in craft.Nodes[id].All(CraftParts.Symmetry)) next.Push(other);
                }
            }
        }

        /// <summary>The new counterparts that only this player has</summary>
        private IEnumerable<string> TwinsOf(Family family, CraftParts craft) => family.Shared.Where(craft.Has)
            .SelectMany(id => craft.Nodes[id].All(CraftParts.Symmetry)).Where(id => craft.Has(id) && !IsShared(id)).Distinct();

        private CraftParts WinnerOf(Family family)
        {
            if (!family.Shared.Any(_mine.Has) || !family.Shared.Any(_theirs.Has)) return null;
            return family.Shared.Any(id => !_mine.Has(id) || !_before.Has(id) || !_mine.HangsAsIn(_before, id)) || TwinsOf(family, _mine).Any() ? _mine : _theirs;
        }

        private void Decide(Family family, CraftParts winner)
        {
            family.Winner = winner;
            foreach (var loser in new[] { _mine, _theirs }.Where(craft => craft != winner))
                foreach (var id in family.Shared.Concat(TwinsOf(family, loser))) _source.Remove(id);
            if (winner == null) return;
            foreach (var id in family.Shared.Where(winner.Has).Concat(TwinsOf(family, winner))) _source[id] = winner;
        }

        /// <summary>
        /// Lets the other player decide, also for the counterparts that hang on these parts.
        /// </summary>
        private void TurnOver(Family family)
        {
            var winner = family.Winner == _mine ? _theirs : _mine;
            var branch = family.Shared.SelectMany(id => _mine.Branch(id).Concat(_theirs.Branch(id))).Where(_families.ContainsKey).Select(id => _families[id]).Distinct();
            foreach (var other in branch.Where(f => f.Winner != null && f != family && (f.Shared.Count > 1 || TwinsOf(f, _mine).Concat(TwinsOf(f, _theirs)).Any())).ToList())
                Decide(other, winner);
            Decide(family, winner);
        }

        #endregion

        #region Connections

        /// <summary>
        /// Two parts that hang on the same node of a third one: ours goes back to where it was, or has no place.
        /// </summary>
        private bool FreeOneNode(HashSet<string> withoutPlace)
        {
            var used = new Dictionary<string, string>();
            foreach (var id in _source.Keys.OrderBy(id => _source[id] == _mine).ToList())
            {
                var parent = ParentOf(id);
                if (parent == null || !_source.ContainsKey(parent)) continue;
                var source = _source[id];
                foreach (var node in new[] { Node(parent, source.NodeWith(parent, id)), Node(id, source.NodeWith(id, parent)) }.Where(n => n != null))
                {
                    if (!used.TryGetValue(node, out var first))
                    {
                        used.Add(node, id);
                        continue;
                    }

                    // KSP puts only one part on a node, so they come from different players and ours is the second one.
                    var ours = _source[id] == _mine ? id : _source[first] == _mine ? first : null;
                    if (ours == null) continue;
                    var family = _families.Values.FirstOrDefault(f => f.Winner == _mine && (f.Shared.Contains(ours) || TwinsOf(f, _mine).Contains(ours)));
                    if (family != null) TurnOver(family);
                    else
                    {
                        _source.Remove(ours);
                        withoutPlace.Add(ours);
                    }
                    return true;
                }
            }
            return false;
        }

        private static string Node(string part, string name) => name == null ? null : part + " " + name;

        /// <summary>
        /// Two changes that are fine alone can take a part off the craft together: we put A on B and the other player B on A, or the other
        /// player took away what we put it on. A part that both still have then hangs as the other one has it.
        /// </summary>
        private bool ConnectOne()
        {
            var connected = Connected();
            foreach (var family in _families.Values.Distinct().Where(f => f.Winner != null && f.Shared.Any(id => _source.ContainsKey(id) && !connected.Contains(id))))
            {
                var other = family.Winner == _mine ? _theirs : _mine;
                if (family.Shared.Any(id => other.ParentOf(id) is string parent && connected.Contains(parent)) && _tried.Add(family.Shared[0] + (other == _mine)))
                {
                    TurnOver(family);
                    return true;
                }
            }
            return false;
        }

        private readonly HashSet<string> _tried = new HashSet<string>();

        private HashSet<string> Connected()
        {
            var children = _source.Keys.Where(id => ParentOf(id) != null).ToLookup(ParentOf);
            var connected = new HashSet<string>();
            var next = new Stack<string>(new[] { _root });
            while (next.Count > 0)
            {
                var id = next.Pop();
                if (!connected.Add(id)) continue;
                foreach (var child in children[id]) next.Push(child);
            }
            return connected;
        }

        #endregion

        #region Parts

        private IEnumerable<CraftNode> BuildParts(HashSet<string> connected)
        {
            var stages = _mine.Order.Any(id => _before.Has(id) && StageKeys.Any(key => _mine.Nodes[id][key] != _before.Nodes[id][key])) ? _mine : _theirs;
            var order = _theirs.Order.Union(_mine.Order).Where(connected.Contains).ToList();
            var children = order.Where(id => ParentOf(id) != null).ToLookup(ParentOf);

            var parts = order.ToDictionary(id => id, id => BuildPart(id, stages, connected, children));
            var next = new Queue<string>(new[] { _root });
            while (next.Count > 0)
            {
                var id = next.Dequeue();
                foreach (var child in children[id])
                {
                    MoveAlong(parts[child], parts[id], _source[child].PlaceOf(id));
                    next.Enqueue(child);
                }
            }
            return order.Select(id => parts[id]);
        }

        private CraftNode BuildPart(string id, CraftParts stages, HashSet<string> connected, ILookup<string, string> children)
        {
            var part = new CraftNode { Name = CraftParts.Part };
            if (!_theirs.Has(id) || !_mine.Has(id) || !_before.Has(id))
            {
                var only = _source[id].Nodes[id];
                part.Values = only.Values.ToList();
                part.Nodes = only.Nodes;
            }
            else
            {
                part.Values = MergeValues(_before.Nodes[id].Values, _mine.Nodes[id].Values, _theirs.Nodes[id].Values);
                part.Nodes = WithForeignModules(MergeLists(_before.Nodes[id].Nodes, _mine.Nodes[id].Nodes, _theirs.Nodes[id].Nodes, NodeKeys,
                    (a, b) => a.ToString() == b.ToString()), _theirs.Nodes[id].Nodes);
                Take(part, _source[id].Nodes[id], CraftParts.IsAttachment);
                TakeSymmetry(part, _source[id].Nodes[id]);
                Take(part, stages.Nodes[id], StageKeys.Contains);
            }

            part.Values.RemoveAll(v => v.Key == CraftParts.Symmetry && !(connected.Contains(v.Value) && IsPair(id, v.Value)));
            Hang(part, id, children[id]);
            return part;
        }

        /// <summary>
        /// The modules of a part are the same as long as a game has the same mods. So nobody removes one: our game does not know it.
        /// </summary>
        public static List<CraftNode> WithForeignModules(List<CraftNode> nodes, List<CraftNode> other)
        {
            var known = new HashSet<string>(NodeKeys(nodes));
            return nodes.Concat(NodeKeys(other).Zip(other, (key, node) => new { key, node })
                .Where(n => n.node.Name == "MODULE" && !known.Contains(n.key)).Select(n => n.node)).ToList();
        }

        /// <summary>
        /// Writes what the part hangs on, and what hangs on it, into the part.
        /// </summary>
        private void Hang(CraftNode part, string id, IEnumerable<string> children)
        {
            var occupants = new Dictionary<string, string>();
            foreach (var child in children)
                if (_source[child].NodeWith(id, child) is string node) occupants[node] = child;
            var parent = ParentOf(id);
            if (parent != null && _source[id].NodeWith(id, parent) is string own) occupants[own] = parent;

            for (var i = 0; i < part.Values.Count; i++)
            {
                if (part.Values[i].Key != CraftParts.StackNode) continue;
                var node = part.Values[i].Value;
                occupants.TryGetValue(CraftParts.NodeName(node), out var occupant);
                part.Values[i] = new KeyValuePair<string, string>(CraftParts.StackNode, CraftParts.WithOccupant(node, occupant));
            }

            // Of a part and the one on its surface either can hold the connection: another root turns the craft around.
            var surface = children.Where(child => _source[child].SurfaceOf(id) == child).Select(child => _source[child])
                .Concat(new[] { _source[id] }.Where(source => parent != null && source.SurfaceOf(id) == parent)).LastOrDefault();
            if (surface != null) Take(part, surface.Nodes[id], key => key == CraftParts.SurfaceNode);
            else part.Values.RemoveAll(v => v.Key == CraftParts.SurfaceNode);

            var links = part.All(CraftParts.Link).Where(children.Contains).ToList();
            links.AddRange(children.Except(links));
            var place = part.Values.FindIndex(v => v.Key == CraftParts.Link);
            if (place < 0) place = part.Values.FindIndex(v => v.Key == CraftParts.Symmetry || v.Key == CraftParts.SurfaceNode || v.Key == CraftParts.StackNode);
            if (place < 0) place = part.Values.Count;
            part.Values.RemoveAll(v => v.Key == CraftParts.Link);
            part.Values.InsertRange(place, links.Select(child => new KeyValuePair<string, string>(CraftParts.Link, child)));
        }

        /// <summary>
        /// KSP saves where a part is in the room, not where on its parent.
        /// </summary>
        private static void MoveAlong(CraftNode part, CraftNode parent, CraftPlace oldParent)
        {
            var newParent = CraftPlace.Of(parent);
            if (newParent.IsNear(oldParent)) return;
            var moved = CraftPlace.Of(part).MovedAlong(oldParent, newParent);
            part.Values[part.Values.FindIndex(v => v.Key == "pos")] = new KeyValuePair<string, string>("pos", moved.Position);
            part.Values[part.Values.FindIndex(v => v.Key == "rot")] = new KeyValuePair<string, string>("rot", moved.Rotation);
        }

        /// <summary>
        /// Both must know of each other, or KSP deletes only one of them later. The root has no counterpart: KSP would delete the whole craft with it.
        /// </summary>
        private bool IsPair(string id, string other) => id != _root && other != _root && _source[other].Nodes[other].All(CraftParts.Symmetry).Contains(id);

        private static void TakeSymmetry(CraftNode part, CraftNode from)
        {
            var place = part.Values.FindIndex(v => v.Key == CraftParts.Symmetry);
            if (place < 0) place = part.Values.FindIndex(v => v.Key == CraftParts.SurfaceNode || v.Key == CraftParts.StackNode);
            if (place < 0) place = part.Values.Count;
            part.Values.RemoveAll(v => v.Key == CraftParts.Symmetry);
            part.Values.InsertRange(place, from.Values.Where(v => v.Key == CraftParts.Symmetry));
        }

        /// <summary>
        /// Takes all values of a kind from one craft.
        /// </summary>
        private static void Take(CraftNode part, CraftNode from, Func<string, bool> isWanted)
        {
            part.Values.RemoveAll(v => isWanted(v.Key) && from[v.Key] == null);
            foreach (var value in from.Values.Where(v => isWanted(v.Key)))
            {
                var index = part.Values.FindIndex(v => v.Key == value.Key);
                if (index >= 0) part.Values[index] = value;
                else part.Values.Add(value);
            }
        }

        #endregion

        #region Values

        private static List<KeyValuePair<string, string>> MergeValues(List<KeyValuePair<string, string>> common, List<KeyValuePair<string, string>> mine,
            List<KeyValuePair<string, string>> theirs) => MergeLists(common, mine, theirs, ValueKeys, IsSame);

        private static bool IsSame(KeyValuePair<string, string> a, KeyValuePair<string, string> b) => a.Key == CraftParts.StackNode
            ? CraftParts.WithOccupant(a.Value, null) == CraftParts.WithOccupant(b.Value, null) : a.Value == b.Value;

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
            v.Key == CraftParts.Link || v.Key == CraftParts.Symmetry ? v.Key + " " + v.Value :
            v.Key == CraftParts.StackNode ? v.Key + " " + CraftParts.NodeName(v.Value) : v.Key));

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

        #endregion
    }
}
