using LmpCommon.Craft;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommonTest
{
    /// <summary>
    /// Players who build one craft over slow connections, with the rules of the server and games that each save a craft a little differently.
    /// </summary>
    [TestClass]
    public class CraftSessionTest
    {
        [TestMethod]
        public void OneChangeMakesOneNewNumber()
        {
            var world = new World(1, 2);
            world.Settle();
            Assert.AreEqual(1, world.Server.Number, "Nobody has changed anything");
            world.Players[0].Add(world.Random);
            world.Settle();
            Assert.AreEqual(2, world.Server.Number);
            Assert.AreEqual(2, Parts(world.Players[1].Craft).Count);
        }

        /// <summary>KSP leaves out the settings of a mod that it does not have when it saves the craft.</summary>
        [TestMethod]
        public void SettingsOfAModStayWhenAPlayerWithoutItChangesThePart()
        {
            var world = new World(1, 2);
            world.Settle();
            world.Players[1].Change(craft => Set(craft.Nodes[0], "istg", "7"));
            world.Settle();
            var pod = Parts(world.Server.Craft)[0];
            Assert.AreEqual("7", pod["istg"]);
            Assert.AreEqual("OnlyPlayer0", pod.Nodes.Single()["name"], "The second game shows its own mod on the part, but the player has set nothing there");
        }

        [TestMethod]
        public void UndoTakesBackOnlyOwnChanges()
        {
            var world = new World(1, 2);
            Player ann = world.Players[0], bob = world.Players[1];
            world.Settle();
            var fin = ann.Add(world.Random);
            world.Settle();
            var lamp = bob.Add(world.Random);
            world.Settle();

            ann.Undo();
            world.Settle();
            CollectionAssert.AreEquivalent(new[] { "pod_1", lamp }, Ids(bob.Craft));
            Assert.IsFalse(ann.Undo(), "Ann has changed nothing else");

            bob.PickUp(Parts(bob.Craft).Single(p => p["part"] == lamp));
            world.Settle();
            Assert.IsFalse(bob.Undo(), "The lamp would be in the hand and on the craft");
            Assert.AreEqual(1, Parts(world.Server.Craft).Count);
            Assert.AreNotEqual(fin, lamp);
        }

        [TestMethod]
        public void PartsInTheHandComeBackWhenThePlayerGoes()
        {
            var world = new World(1, 2);
            Player ann = world.Players[0], bob = world.Players[1];
            world.Settle();
            for (var i = 0; i < 12; i++)
            {
                bob.Add(world.Random);
                world.Settle();
            }
            var before = Describe(bob.Craft);

            var parts = Parts(ann.Craft);
            var outer = parts.First(p => p.All("link").Any() && p["part"] != "pod_1");
            ann.PickUp(parts.Single(p => p["part"] == outer.All("link").First()));
            world.Settle();
            ann.PickUp(Parts(ann.Craft).Single(p => p["part"] == outer["part"]));
            world.Settle();
            Assert.IsTrue(Parts(bob.Craft).Count < parts.Count - 1);
            Assert.AreEqual(parts.Count - Parts(bob.Craft).Count, world.Server.HeldBy("Player0"));

            world.Leave(ann);
            world.Settle();
            Assert.AreEqual(before, Describe(bob.Craft));
        }

        [TestMethod]
        public void PartsThatThePlayerThrewAwayDoNotComeBack()
        {
            var world = new World(1, 2);
            Player ann = world.Players[0], bob = world.Players[1];
            world.Settle();
            var fin = ann.Add(world.Random);
            world.Settle();
            ann.PickUp(Parts(ann.Craft).Single(p => p["part"] == fin));
            world.Settle();
            Assert.AreEqual(1, world.Server.HeldBy("Player0"));
            ann.Hand.Clear();
            world.Settle();
            Assert.AreEqual(0, world.Server.HeldBy("Player0"));
            world.Leave(ann);
            world.Settle();
            CollectionAssert.AreEqual(new[] { "pod_1" }, Ids(bob.Craft));
        }

        [TestMethod]
        public void NoPartGetsLostWhenNobodyRemovesOne()
        {
            var conflicts = 0;
            for (var seed = 0; seed < 60; seed++)
            {
                var world = new World(seed, 2 + seed % 3);
                var added = new List<string> { "pod_1" };
                world.Play(80, player =>
                {
                    switch (world.Random.Next(6))
                    {
                        case 0: player.Move(world.Random); break;
                        case 1: player.Reattach(world.Random); break;
                        case 2: player.PutDown(world.Random); break;
                        default: added.Add(player.Add(world.Random)); break;
                    }
                });
                world.Settle();
                conflicts += world.Players.Sum(p => p.Returned);

                AssertSameWholeCraft(world, seed);
                CollectionAssert.AreEquivalent(added.ToArray(), Ids(world.Server.Craft).Concat(world.Players.SelectMany(p => p.Hand).Select(p => p["part"])).ToArray(), $"Seed {seed}");
            }
            Assert.IsTrue(conflicts > 5, $"Only {conflicts} times two players used the same node");
        }

        /// <summary>
        /// Nobody removes a part and everybody places with symmetry, so each pair has two parts in the end, whoever moved it at the same moment.
        /// Nothing hangs on a pair: KSP would delete that together with the counterpart.
        /// </summary>
        [TestMethod]
        public void APairStaysAPair()
        {
            for (var seed = 0; seed < 60; seed++)
            {
                var world = new World(seed, 2 + seed % 3);
                world.Play(80, player =>
                {
                    switch (world.Random.Next(5))
                    {
                        case 0: player.Add(world.Random, false); break;
                        case 1: player.AddPair(world.Random); break;
                        case 2: player.Move(world.Random); break;
                        default: player.MovePair(world.Random); break;
                    }
                });
                world.Settle();

                AssertSameWholeCraft(world, seed);
                var pairs = Parts(world.Server.Craft).Where(p => p["pair"] != null).GroupBy(p => p["pair"]).Select(g => $"{g.Key}: {g.Count()}").ToArray();
                var inHand = world.Players.SelectMany(p => p.Hand).Select(p => p["pair"]).ToArray();
                CollectionAssert.AreEquivalent(world.Players.SelectMany(p => p.Pairs).Except(inHand).Select(p => $"{p}: 2").ToArray(), pairs, $"Seed {seed}");
            }
        }

        [TestMethod]
        public void TheCraftStaysWholeWhateverPlayersDo()
        {
            for (var seed = 0; seed < 120; seed++)
            {
                var world = new World(seed, 2 + seed % 3);
                world.Play(100, player =>
                {
                    switch (world.Random.Next(15))
                    {
                        case 0: player.Move(world.Random); break;
                        case 1: player.Reattach(world.Random); break;
                        case 2: player.PickUp(world.Random); break;
                        case 3: player.PutDown(world.Random); break;
                        case 4: player.Hand.Clear(); break;
                        case 5: player.Undo(); break;
                        case 6: player.NewRoot(world.Random); break;
                        case 8:
                        case 9: player.AddPair(world.Random); break;
                        case 10: player.MovePair(world.Random); break;
                        case 7 when world.Players.Count > 2 && world.Random.Next(4) == 0: world.Leave(player); break;
                        default: player.Add(world.Random); break;
                    }
                });
                world.Settle();
                AssertSameWholeCraft(world, seed);
            }
        }

        private static List<CraftNode> Parts(string craft) => CraftNode.Parse(craft).Nodes;

        private static string[] Ids(string craft) => Parts(craft).Select(p => p["part"]).ToArray();

        private static void AssertSameWholeCraft(World world, int seed)
        {
            foreach (var player in world.Players)
            {
                Assert.IsNull(CraftCheck.FindFault(player.Craft, _ => true), $"Seed {seed}");
                Assert.AreEqual(Describe(world.Server.Craft), Describe(player.Craft), $"Seed {seed}: {player.Name}");
            }

            var parts = Parts(world.Server.Craft).ToDictionary(p => p["part"]);
            foreach (var part in parts.Values)
                foreach (var other in part.All("sym")) Assert.IsTrue(parts[other].All("sym").Contains(part["part"]), $"Seed {seed}: {part["part"]} and {other}");
            foreach (var pair in parts.Values.Where(p => p["pair"] != null).GroupBy(p => p["pair"])) Assert.IsTrue(pair.Count() <= 2, $"Seed {seed}: {pair.Count()} of a pair");
            foreach (var part in parts.Values)
            {
                Assert.IsTrue(part.Nodes.Any(m => m["name"] == part["madeWith"]), $"Seed {seed}: {part["part"]} has lost the settings of a mod");
                foreach (var node in part.All("attN").Where(n => !n.Contains("Null")))
                {
                    var other = node.Split(',')[1].Substring(0, node.Split(',')[1].LastIndexOf('_'));
                    Assert.IsTrue(part.All("link").Contains(other) || parts[other].All("link").Contains(part["part"]), $"Seed {seed}: {node} of {part["part"]} is not on it");
                    Assert.IsTrue(parts[other].All("attN").Any(n => n.Contains("," + part["part"] + "_")), $"Seed {seed}: only one side knows of {node}");
                }
            }
        }

        /// <summary>Without what differs between the games</summary>
        private static string Describe(string craft) => RootOf(CraftNode.Parse(craft))["part"] + "\n" + string.Join("\n", Parts(craft).OrderBy(p => p["part"]).Select(p =>
            $"{p["part"]} {p["pos"]} on {p["srfN"]} {string.Join(" ", p.All("attN"))} with {string.Join(" ", p.All("link").OrderBy(l => l))}"));

        private static CraftNode RootOf(CraftNode craft) => craft.Nodes.First(part => !craft.Nodes.Any(n => n.All("link").Contains(part["part"])));

        private static void Set(CraftNode part, string key, string value)
        {
            part.Values.RemoveAll(v => v.Key == key);
            part.Values.Add(new KeyValuePair<string, string>(key, value));
        }

        private class World
        {
            public readonly Random Random;
            public readonly List<Player> Players = new List<Player>();
            public readonly SharedCraft Server;
            private readonly Queue<Action> _toServer = new Queue<Action>();

            public World(int seed, int players)
            {
                Random = new Random(seed);
                var craft = new CraftNode();
                craft.Nodes.Add(Player.NewPart("pod_1", "0,10,0", "Player0"));
                Server = new SharedCraft("Player0", craft.ToString());
                for (var i = 0; i < players; i++)
                {
                    var player = new Player { Name = "Player" + i };
                    player.Craft = i == 0 ? craft.ToString() : new CraftNode().ToString();
                    player.Session = i == 0 ? CraftSession.Opened(craft.ToString()) : CraftSession.Joined();
                    Server.Join(player.Name);
                    player.FromServer.Enqueue((1, "Player0", craft.ToString()));
                    Players.Add(player);
                }
            }

            public void Play(int steps, Action<Player> act)
            {
                for (var step = 0; step < steps; step++)
                {
                    var player = Players[Random.Next(Players.Count)];
                    if (Random.Next(4) == 0 && CraftCheck.HasParts(player.Craft)) act(player);
                    Step();
                }
            }

            /// <summary>One thing happens somewhere: a message arrives, or a game loads or sends.</summary>
            private void Step()
            {
                if (Random.Next(3) == 0 && _toServer.Count > 0)
                {
                    _toServer.Dequeue()();
                    return;
                }

                var player = Players[Random.Next(Players.Count)];
                if (player.FromServer.Count > 0 && Random.Next(2) == 0)
                {
                    var (number, author, craft) = player.FromServer.Dequeue();
                    player.Session.Receive(number, author == player.Name, craft);
                }
                else if (player.Session.HasNews) player.LoadNews();
                else if (player.Session.TakeChange(player.Craft) is string changed)
                {
                    var number = player.Session.Number;
                    var hand = player.InHand;
                    _toServer.Enqueue(() =>
                    {
                        if (Server.Change(player.Name, number, changed, hand)) SendToAll();
                    });
                }
                else if (string.Join(" ", player.InHand) != player.HandSent)
                {
                    var hand = player.InHand;
                    player.HandSent = string.Join(" ", hand);
                    _toServer.Enqueue(() => Server.Hold(player.Name, hand));
                }
            }

            private void SendToAll()
            {
                foreach (var player in Players) player.FromServer.Enqueue((Server.Number, Server.Author, Server.Craft));
            }

            public void Leave(Player player)
            {
                Players.Remove(player);
                _toServer.Enqueue(() =>
                {
                    if (Server.Leave(player.Name, out _)) SendToAll();
                });
            }

            public void Settle()
            {
                for (var i = 0; i < 3000; i++) Step();
            }
        }

        private class Player
        {
            public string Name;
            public string Craft;
            public CraftSession Session;
            public int Returned;
            public string HandSent = string.Empty;

            /// <summary>The pairs that this player has made</summary>
            public readonly List<string> Pairs = new List<string>();

            /// <summary>Branches of parts that are not on the craft</summary>
            public readonly List<CraftNode> Hand = new List<CraftNode>();
            public readonly Queue<(int Number, string Author, string Craft)> FromServer = new Queue<(int, string, string)>();
            private static int _parts = 1;

            public string[] InHand => Hand.Select(p => p["part"]).ToArray();

            /// <summary>
            /// Every game writes some values in its own way, drops the settings of mods that it does not have, and adds those of its own mods.
            /// </summary>
            public string AsSaved(string craft)
            {
                var node = CraftNode.Parse(craft);
                foreach (var part in node.Nodes)
                {
                    Set(part, "savedBy", Name);
                    part.Nodes.RemoveAll(m => m["name"] != "Only" + Name);
                    if (part.Nodes.Count == 0) part.Nodes.Add(OwnModule(Name));
                }
                return node.ToString();
            }

            public void LoadNews()
            {
                var old = Craft;
                Craft = AsSaved(Session.TakeNews(Craft, out var withoutPlace));
                Session.Loaded(Craft);
                var before = CraftNode.Parse(old);
                foreach (var id in withoutPlace)
                {
                    if (!before.Nodes.Any(n => n["part"] == id)) continue; // It went with its counterpart.
                    Returned++;
                    Hand.AddRange(Take(before, before.Nodes.Single(n => n["part"] == id)));
                }

                var onCraft = Ids(Craft).ToList();
                for (var i = 0; i < onCraft.Count; i++) onCraft.AddRange(Hand.Where(p => p["part"] == onCraft[i]).SelectMany(p => p.All("link")).Except(onCraft).ToList());
                Hand.RemoveAll(p => onCraft.Contains(p["part"]));
                foreach (var part in Hand)
                    foreach (var gone in part.All("link").Intersect(onCraft).ToList())
                    {
                        part.Values.RemoveAll(v => v.Key == "link" && v.Value == gone);
                        Free(part, gone);
                    }
            }

            public bool Undo()
            {
                if (!(Session.Undo(Craft, InHand) is string craft)) return false;
                if (CraftCheck.FindFault(craft, _ => true) == null) Craft = AsSaved(craft);
                Session.Loaded(Craft);
                return true;
            }

            public void Change(Action<CraftNode> change)
            {
                var craft = CraftNode.Parse(Craft);
                change(craft);
                Craft = craft.ToString();
                Session.Observe(Craft);
            }

            public static CraftNode NewPart(string id, string position, string player)
            {
                var part = new CraftNode { Name = "PART" };
                Set(part, "part", id);
                Set(part, "pos", position);
                Set(part, "rot", "0,0,0,1");
                Set(part, "istg", "0");
                part.Values.Add(new KeyValuePair<string, string>("attN", "top,Null_0_0|1|0"));
                part.Values.Add(new KeyValuePair<string, string>("attN", "bottom,Null_0_0|-1|0"));
                Set(part, "madeWith", "Only" + player);
                part.Nodes.Add(OwnModule(player));
                return part;
            }

            private static CraftNode OwnModule(string player)
            {
                var module = new CraftNode { Name = "MODULE" };
                Set(module, "name", "Only" + player);
                return module;
            }

            public string Add(Random random, bool alsoOnPairs = true)
            {
                var id = "part_" + ++_parts;
                Change(craft => Attach(craft, new List<CraftNode> { NewPart(id, Somewhere(random), Name) }, random, alsoOnPairs));
                return id;
            }

            public void AddPair(Random random) => Change(craft =>
            {
                var part = NewPart("part_" + ++_parts, Somewhere(random), Name);
                Set(part, "pair", part["part"]);
                Pairs.Add(part["part"]);
                AttachPair(craft, new List<CraftNode> { part }, random);
            });

            /// <summary>
            /// Takes any of the two that the others know. KSP deletes the other one and makes a new one at the new place. When both players moved
            /// a pair and then its new half before anything was sent, nothing would tell that the four parts are one pair.
            /// </summary>
            public void MovePair(Random random) => Change(craft =>
            {
                var pairs = craft.Nodes.Where(n => n.All("sym").Any() && Session.TakenOff(new[] { n["part"] }).Any()).ToList();
                if (pairs.Count == 0) return;
                var branch = Take(craft, pairs[random.Next(pairs.Count)]);
                Set(branch[0], "pos", Somewhere(random));
                AttachPair(craft, branch, random);
            });

            private static void AttachPair(CraftNode craft, List<CraftNode> branch, Random random)
            {
                var parents = craft.Nodes.Where(n => n["pair"] == null).ToList();
                if (parents.Count == 0) parents = craft.Nodes.ToList();
                var parent = parents[random.Next(parents.Count)];
                var twins = branch.Select(part => CraftNode.Parse(new CraftNode { Nodes = { part } }.ToString()).Nodes[0]).ToList();
                var numbers = branch.ToDictionary(part => part["part"], _ => "part_" + ++_parts);
                foreach (var twin in twins)
                    twin.Values = twin.Values.Select(v => new KeyValuePair<string, string>(v.Key, v.Key == "pair" || v.Key == "madeWith" ? v.Value :
                        numbers.Aggregate(v.Value, (text, n) => System.Text.RegularExpressions.Regex.Replace(text, $@"\b{n.Key}\b", n.Value)))).ToList();
                for (var i = 0; i < branch.Count; i++)
                {
                    branch[i].Values.Add(new KeyValuePair<string, string>("sym", twins[i]["part"]));
                    twins[i].Values.Add(new KeyValuePair<string, string>("sym", branch[i]["part"]));
                }

                Set(twins[0], "pos", string.Join(",", twins[0]["pos"].Split(',').Select((n, i) => i == 0 ? "-" + n : n)));
                foreach (var side in new[] { branch, twins })
                {
                    parent.Values.Add(new KeyValuePair<string, string>("link", side[0]["part"]));
                    Set(side[0], "srfN", "srfAttach," + parent["part"]);
                    craft.Nodes.AddRange(side);
                }
            }

            public void Move(Random random) => Change(craft => Set(Any(craft, random), "pos", Somewhere(random)));

            public void Reattach(Random random) => Change(craft =>
            {
                if (craft.Nodes.Count > 1) Attach(craft, Take(craft, AnyButRoot(craft, random)), random);
            });

            public void PickUp(Random random)
            {
                var craft = CraftNode.Parse(Craft);
                if (craft.Nodes.Count > 1) PickUp(AnyButRoot(craft, random));
            }

            public void PickUp(CraftNode part) => Change(craft => Hand.AddRange(Take(craft, craft.Nodes.Single(n => n["part"] == part["part"]))));

            public void PutDown(Random random)
            {
                if (Hand.Count == 0) return;
                var hand = new CraftNode { Nodes = Hand.ToList() };
                var children = Hand.SelectMany(p => p.All("link")).ToList();
                var branch = Take(hand, Hand.First(p => !children.Contains(p["part"])));
                Hand.RemoveAll(branch.Contains);
                Change(craft => Attach(craft, branch, random));
            }

            /// <summary>KSP turns the connections between the old and the new root around, and leaves the order of the parts as it was.</summary>
            public void NewRoot(Random random) => Change(craft =>
            {
                var root = Any(craft, random);
                CraftNode child = null;
                for (var part = root; part != null;)
                {
                    var parent = craft.Nodes.FirstOrDefault(n => n.All("link").Contains(part["part"]));
                    part.Values.RemoveAll(v => v.Key == "srfN");
                    if (child != null)
                    {
                        part.Values.RemoveAll(v => v.Key == "link" && v.Value == child["part"]);
                        child.Values.Add(new KeyValuePair<string, string>("link", part["part"]));
                        if (!child.All("attN").Any(n => n.Contains("," + part["part"] + "_"))) Set(part, "srfN", "srfAttach," + child["part"]);
                    }
                    child = part;
                    part = parent;
                }

                // KSP ends the symmetry of parts that are no longer the same.
                var parents = craft.Nodes.SelectMany(n => n.All("link").Select(id => new { id, parent = n })).ToDictionary(l => l.id, l => l.parent);
                bool IsPair(CraftNode part) => part.All("sym").FirstOrDefault() is string id && parents.TryGetValue(id, out var other) && parents.TryGetValue(part["part"], out var own) &&
                                               (own == other || own.All("sym").Contains(other["part"]) && IsPair(own));
                foreach (var part in craft.Nodes.Where(n => !IsPair(n)).ToList()) part.Values.RemoveAll(v => v.Key == "sym");
            });

            private static CraftNode AnyButRoot(CraftNode craft, Random random)
            {
                var root = RootOf(craft);
                var others = craft.Nodes.Where(n => n != root).ToList();
                return others[random.Next(others.Count)];
            }

            private static CraftNode Any(CraftNode craft, Random random) => craft.Nodes[random.Next(craft.Nodes.Count)];

            private static string Somewhere(Random random) => $"{random.Next(9)},{random.Next(9)},{random.Next(9)}";

            /// <summary>On a free node below another part, otherwise on its surface</summary>
            private static void Attach(CraftNode craft, List<CraftNode> branch, Random random, bool alsoOnPairs = true)
            {
                CraftNode parent = Any(craft, random), part = branch[0];
                while (!alsoOnPairs && parent["pair"] != null) parent = Any(craft, random);
                parent.Values.Add(new KeyValuePair<string, string>("link", part["part"]));
                if (random.Next(2) == 0 && parent.All("attN").Contains("bottom,Null_0_0|-1|0") && part.All("attN").Contains("top,Null_0_0|1|0"))
                {
                    Occupy(parent, "bottom", part);
                    Occupy(part, "top", parent);
                }
                else Set(part, "srfN", "srfAttach," + parent["part"]);
                craft.Nodes.AddRange(branch);
            }

            private static void Occupy(CraftNode part, string node, CraftNode other)
            {
                var index = part.Values.FindIndex(v => v.Key == "attN" && v.Value.StartsWith(node + ","));
                part.Values[index] = new KeyValuePair<string, string>("attN", part.Values[index].Value.Replace("Null_0", other["part"]));
            }

            private static void Free(CraftNode part, string other) => part.Values = part.Values.Select(v =>
                new KeyValuePair<string, string>(v.Key, v.Key == "attN" ? v.Value.Replace("," + other + "_", ",Null_0_") : v.Value)).ToList();

            /// <summary>Takes the part off with all that hangs on it. KSP deletes the counterparts.</summary>
            private static List<CraftNode> Take(CraftNode craft, CraftNode part)
            {
                var parent = craft.Nodes.FirstOrDefault(n => n.All("link").Contains(part["part"]));
                parent?.Values.RemoveAll(v => v.Key == "link" && v.Value == part["part"]);
                part.Values.RemoveAll(v => v.Key == "srfN");
                parent?.Values.RemoveAll(v => v.Key == "srfN" && v.Value.EndsWith("," + part["part"]));
                if (parent != null)
                {
                    Free(parent, part["part"]);
                    Free(part, parent["part"]);
                }
                var taken = new List<CraftNode> { part };
                for (var i = 0; i < taken.Count; i++) taken.AddRange(taken[i].All("link").Select(child => craft.Nodes.Single(n => n["part"] == child)));
                foreach (var one in taken) craft.Nodes.Remove(one);

                foreach (var other in part.All("sym").ToList())
                    if (craft.Nodes.SingleOrDefault(n => n["part"] == other) is CraftNode counterpart) Take(craft, counterpart);
                foreach (var one in taken) one.Values.RemoveAll(v => v.Key == "sym");
                foreach (var one in craft.Nodes) one.Values.RemoveAll(v => v.Key == "sym" && !craft.Nodes.Any(n => n["part"] == v.Value));
                return taken;
            }
        }
    }
}
