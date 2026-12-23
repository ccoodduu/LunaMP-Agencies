using LmpCommon.Craft;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommonTest
{
    /// <summary>
    /// Players who build one craft over slow connections, with a server that numbers the changes as SharedEditorSystem does.
    /// </summary>
    [TestClass]
    public class CraftSessionTest
    {
        [TestMethod]
        public void NobodySendsWhatOthersChanged()
        {
            var world = new World(1, 2);
            world.Settle();
            world.Players[0].Add("fin", world.Random);
            world.Settle();
            Assert.AreEqual(2, world.Number, "One change makes one new number, although every game saves the craft a little differently");
            Assert.AreEqual(2, Parts(world.Players[1].Craft).Count);
        }

        [TestMethod]
        public void AnEmptyEditorDoesNotEmptyTheCraft()
        {
            var world = new World(1, 2);
            world.Settle();
            world.Players[1].Craft = new CraftNode().ToString();
            world.Settle();
            Assert.AreEqual(1, world.Number);
            world.Players[0].Add("fin", world.Random);
            world.Settle();
            Assert.AreEqual(2, Parts(world.Players[1].Craft).Count, "The player sees the craft again when somebody changes it");
        }

        [TestMethod]
        public void EverybodyEndsWithTheSameWholeCraft()
        {
            for (var seed = 0; seed < 300; seed++)
            {
                var world = new World(seed, 2 + seed % 3);
                var added = new List<string>();
                for (var step = 0; step < 60; step++)
                {
                    var player = world.Players[world.Random.Next(world.Players.Count)];
                    if (world.Random.Next(4) == 0 && player.Ready)
                    {
                        if (world.Random.Next(3) > 0) added.Add(player.Add("part", world.Random));
                        else player.Move(world.Random);
                    }
                    world.Step();
                }
                world.Settle();

                var crafts = world.Players.Select(p => Describe(p.Craft)).Distinct().ToArray();
                Assert.AreEqual(1, crafts.Length, $"Seed {seed}:\n{string.Join("\n---\n", crafts)}");
                CollectionAssert.AreEquivalent(added.Append("pod_1").ToArray(), Parts(world.Players[0].Craft).Select(p => p["part"]).ToArray(), $"Seed {seed}: nobody removed a part");
                AssertIsTree(world.Players[0].Craft, seed);
            }
        }

        [TestMethod]
        public void ACraftStaysWholeWhenPlayersAlsoRemoveParts()
        {
            for (var seed = 0; seed < 300; seed++)
            {
                var world = new World(seed, 2 + seed % 3);
                for (var step = 0; step < 80; step++)
                {
                    var player = world.Players[world.Random.Next(world.Players.Count)];
                    if (world.Random.Next(4) == 0 && player.Ready)
                        switch (world.Random.Next(5))
                        {
                            case 0: player.Remove(world.Random); break;
                            case 1: player.Move(world.Random); break;
                            case 2: player.Reattach(world.Random); break;
                            default: player.Add("part", world.Random); break;
                        }
                    world.Step();
                }
                world.Settle();

                var crafts = world.Players.Select(p => Describe(p.Craft)).Distinct().ToArray();
                Assert.AreEqual(1, crafts.Length, $"Seed {seed}:\n{string.Join("\n---\n", crafts)}");
                AssertIsTree(world.Players[0].Craft, seed);
            }
        }

        private static List<CraftNode> Parts(string craft) => CraftNode.Parse(craft).Nodes;

        /// <summary>Without what differs between the games</summary>
        private static string Describe(string craft) => string.Join("\n", Parts(craft).OrderBy(p => p["part"]).Select(p =>
            p["part"] + " " + p["pos"] + " on " + p["srfN"] + " with " + string.Join(" ", p.All("link").OrderBy(l => l))));

        private static void AssertIsTree(string craft, int seed)
        {
            var parts = Parts(craft).ToDictionary(p => p["part"]);
            var reached = new List<string>();
            void Visit(string id)
            {
                reached.Add(id);
                Assert.IsTrue(reached.Count <= parts.Count, $"Seed {seed}: a part hangs on two others");
                foreach (var child in parts[id].All("link"))
                {
                    Assert.AreEqual("srfAttach," + id, parts[child]["srfN"], $"Seed {seed}: {child} hangs on another part than {id}");
                    Visit(child);
                }
            }
            Visit(Parts(craft)[0]["part"]);
            CollectionAssert.AreEquivalent(parts.Keys.ToArray(), reached, $"Seed {seed}");
        }

        private class World
        {
            public readonly Random Random;
            public readonly List<Player> Players = new List<Player>();
            public int Number = 1;
            private readonly Queue<(Player From, int Number, string Craft)> _toServer = new Queue<(Player, int, string)>();

            public World(int seed, int players)
            {
                Random = new Random(seed);
                var pod = new CraftNode();
                var part = new CraftNode { Name = "PART" };
                foreach (var value in new[] { "part=pod_1", "pos=0,10,0", "rot=0,0,0,1" })
                    part.Values.Add(new KeyValuePair<string, string>(value.Split('=')[0], value.Split('=')[1]));
                pod.Nodes.Add(part);
                for (var i = 0; i < players; i++)
                {
                    var player = new Player { Name = "Player" + i, Craft = i == 0 ? pod.ToString() : new CraftNode().ToString() };
                    player.Session = i == 0 ? CraftSession.Opened(player.Craft) : CraftSession.Joined();
                    player.FromServer.Enqueue((1, "Player0", pod.ToString()));
                    Players.Add(player);
                }
            }

            /// <summary>One thing happens somewhere: a message arrives, or a game loads or sends.</summary>
            public void Step()
            {
                if (Random.Next(3) == 0 && _toServer.Count > 0)
                {
                    var change = _toServer.Dequeue();
                    if (change.Number != Number) return;
                    Number++;
                    foreach (var player in Players) player.FromServer.Enqueue((Number, change.From.Name, change.Craft));
                    return;
                }

                var one = Players[Random.Next(Players.Count)];
                if (one.FromServer.Count > 0 && Random.Next(2) == 0)
                {
                    var (number, author, craft) = one.FromServer.Dequeue();
                    one.Session.Receive(number, author == one.Name, craft);
                }
                else if (one.Session.HasNews)
                {
                    one.Craft = one.AsSaved(one.Session.TakeNews(one.Craft));
                    one.Session.Loaded(one.Craft);
                }
                else if (one.Session.Changed(one.Craft) is string changed) _toServer.Enqueue((one, one.Session.Number, changed));
            }

            public void Settle()
            {
                for (var i = 0; i < 2000; i++) Step();
            }
        }

        private class Player
        {
            public string Name;
            public string Craft;
            public CraftSession Session;
            public readonly Queue<(int Number, string Author, string Craft)> FromServer = new Queue<(int, string, string)>();
            private static int _parts = 1;

            public bool Ready => Parts(Craft).Count > 0;

            /// <summary>Every game writes some values in its own way.</summary>
            public string AsSaved(string craft)
            {
                var node = CraftNode.Parse(craft);
                foreach (var part in node.Nodes)
                {
                    part.Values.RemoveAll(v => v.Key == "savedBy");
                    part.Values.Add(new KeyValuePair<string, string>("savedBy", Name));
                }
                return node.ToString();
            }

            public string Add(string name, Random random)
            {
                var craft = CraftNode.Parse(Craft);
                var id = name + "_" + ++_parts;
                var part = new CraftNode { Name = "PART" };
                part.Values.Add(new KeyValuePair<string, string>("part", id));
                part.Values.Add(new KeyValuePair<string, string>("pos", $"{random.Next(9)},{random.Next(9)},{random.Next(9)}"));
                part.Values.Add(new KeyValuePair<string, string>("rot", "0,0,0,1"));
                Attach(craft, part, craft.Nodes[random.Next(craft.Nodes.Count)]);
                craft.Nodes.Add(part);
                Craft = craft.ToString();
                return id;
            }

            public void Move(Random random)
            {
                var craft = CraftNode.Parse(Craft);
                var part = craft.Nodes[random.Next(craft.Nodes.Count)];
                Replace(part, "pos", $"{random.Next(9)},{random.Next(9)},{random.Next(9)}");
                Craft = craft.ToString();
            }

            public void Remove(Random random)
            {
                var craft = CraftNode.Parse(Craft);
                if (craft.Nodes.Count == 1) return;
                foreach (var part in Take(craft, craft.Nodes[random.Next(1, craft.Nodes.Count)])) craft.Nodes.Remove(part);
                Craft = craft.ToString();
            }

            public void Reattach(Random random)
            {
                var craft = CraftNode.Parse(Craft);
                if (craft.Nodes.Count == 1) return;
                var part = craft.Nodes[random.Next(1, craft.Nodes.Count)];
                var taken = Take(craft, part);
                var left = craft.Nodes.Except(taken).ToList();
                part.Values.RemoveAll(v => v.Key == "srfN");
                Attach(craft, part, left[random.Next(left.Count)]);
                Craft = craft.ToString();
            }

            private static void Attach(CraftNode craft, CraftNode part, CraftNode parent)
            {
                part.Values.Add(new KeyValuePair<string, string>("srfN", "srfAttach," + parent["part"]));
                parent.Values.Add(new KeyValuePair<string, string>("link", part["part"]));
            }

            /// <summary>Takes the part off and returns it with all that hangs on it.</summary>
            private static List<CraftNode> Take(CraftNode craft, CraftNode part)
            {
                foreach (var other in craft.Nodes) other.Values.RemoveAll(v => v.Key == "link" && v.Value == part["part"]);
                var taken = new List<CraftNode> { part };
                for (var i = 0; i < taken.Count; i++)
                    taken.AddRange(taken[i].All("link").Select(child => craft.Nodes.Single(n => n["part"] == child)));
                return taken;
            }

            private static void Replace(CraftNode part, string key, string value) =>
                part.Values[part.Values.FindIndex(v => v.Key == key)] = new KeyValuePair<string, string>(key, value);
        }
    }
}
