using LmpCommon.Craft;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommonTest
{
    /// <summary>
    /// Two players build one craft and change it at the same moment. "Mine" is what our game has, "theirs" what the server accepted first.
    /// </summary>
    [TestClass]
    public class CraftMergeTest
    {
        [TestMethod]
        public void ACraftIsReadAndWrittenWithoutAChange()
        {
            var text = Rocket().ToString();
            Assert.AreEqual(text, CraftNode.Parse(text).ToString());
            Assert.AreEqual(text, CraftNode.Parse(text.Replace("\n", "\r\n")).ToString());
        }

        [TestMethod]
        public void ADamagedCraftIsRefused()
        {
            var text = Rocket().ToString();
            Assert.ThrowsException<FormatException>(() => CraftNode.Parse(text.Substring(0, text.Length - 3)));
            Assert.ThrowsException<FormatException>(() => CraftNode.Parse(text + "}\n"));
        }

        /// <summary>Such a text has 500 bytes on its way, and ended the server.</summary>
        [TestMethod]
        public void ACraftWithEndlessNodesInNodesIsRefused()
        {
            var text = string.Concat(Enumerable.Repeat("N\n{\n", 100000)) + string.Concat(Enumerable.Repeat("}\n", 100000));
            Assert.AreEqual("It has too many nodes in nodes", CraftCheck.FindFault(text, _ => true));
        }

        [TestMethod]
        public void WhenOnlyOnePlayerChangedSomethingItIsTaken()
        {
            var changed = Rocket();
            Put(changed, "fin_7", "tank_2", "1,8,0");
            Assert.AreEqual(changed.ToString(), Merge(Rocket(), changed, Rocket()).ToString());
            Assert.AreEqual(changed.ToString(), Merge(Rocket(), Rocket(), changed).ToString());
        }

        [TestMethod]
        public void TwoPartsPlacedAtTheSameMomentBothStay()
        {
            var mine = Rocket();
            Put(mine, "fin_7", "tank_2", "1,8,0");
            var theirs = Rocket();
            Put(theirs, "lamp_8", "tank_2", "0,8,1");

            var merged = Merge(Rocket(), mine, theirs);

            CollectionAssert.AreEquivalent(new[] { "pod_1", "tank_2", "engine_3", "fin_7", "lamp_8" }, Ids(merged));
            CollectionAssert.AreEquivalent(new[] { "engine_3", "fin_7", "lamp_8" }, Part(merged, "tank_2").All("link").ToArray());
            CollectionAssert.AreEqual(new[] { "pod_1", "tank_2", "engine_3", "lamp_8", "fin_7" }, Ids(merged), "The order of the others stays");
        }

        [TestMethod]
        public void APartThatOnePlayerRemovedIsGoneWithWhatTheOtherPutOnIt()
        {
            var mine = Rocket();
            Remove(mine, "engine_3");
            var theirs = Rocket();
            Put(theirs, "fin_7", "engine_3", "1,6,0");

            foreach (var merged in new[] { Merge(Rocket(), mine, theirs), Merge(Rocket(), theirs, mine) })
            {
                CollectionAssert.AreEquivalent(new[] { "pod_1", "tank_2" }, Ids(merged));
                Assert.AreEqual(0, Part(merged, "tank_2").All("link").Count());
                Assert.IsTrue(Part(merged, "tank_2").All("attN").Contains("bottom,Null_0_0|-1|0"), "The node below the tank is free again");
            }
        }

        [TestMethod]
        public void APartThatOnePlayerPutsSomewhereElseMovesOnlyOnce()
        {
            var mine = Rocket();
            Remove(mine, "engine_3");
            Put(mine, "engine_3", "pod_1", "0,12,0");
            var theirs = Rocket();
            Put(theirs, "fin_7", "tank_2", "1,8,0");

            var merged = Merge(Rocket(), mine, theirs);

            CollectionAssert.AreEquivalent(new[] { "pod_1", "tank_2", "engine_3", "fin_7" }, Ids(merged));
            CollectionAssert.AreEquivalent(new[] { "tank_2", "engine_3" }, Part(merged, "pod_1").All("link").ToArray());
            CollectionAssert.AreEquivalent(new[] { "fin_7" }, Part(merged, "tank_2").All("link").ToArray());
            Assert.AreEqual("0,12,0", Part(merged, "engine_3")["pos"]);
        }

        [TestMethod]
        public void APartThatBothPutSomewhereElseHangsOnOnePart()
        {
            var common = Rocket();
            Put(common, "fin_7", "tank_2", "1,8,0");
            var mine = CraftNode.Parse(common.ToString());
            Remove(mine, "fin_7");
            Put(mine, "fin_7", "pod_1", "1,10,0");
            var theirs = CraftNode.Parse(common.ToString());
            Remove(theirs, "fin_7");
            Put(theirs, "fin_7", "engine_3", "1,6,0");

            var merged = Merge(common, mine, theirs);

            CollectionAssert.AreEquivalent(new[] { "pod_1", "tank_2", "engine_3", "fin_7" }, Ids(merged));
            Assert.AreEqual("pod_1", merged.Nodes.Single(n => n.All("link").Contains("fin_7"))["part"]);
            Assert.AreEqual("1,10,0", Part(merged, "fin_7")["pos"]);
        }

        /// <summary>
        /// KSP saves places in the room. The fin would stay in the air where the tank was.
        /// </summary>
        [TestMethod]
        public void APartGoesAlongWhenTheOtherPlayerMovesWhatItHangsOn()
        {
            var mine = Rocket();
            foreach (var id in new[] { "tank_2", "engine_3" })
            {
                var place = Part(mine, id)["pos"].Split(',').Select(double.Parse).ToArray();
                Set(mine, id, "pos", $"{place[0]},{place[1]},{place[2] + 5}");
            }
            Set(mine, "tank_2", "rot", "0,0.707106781,0,0.707106781"); // a quarter turn around the long axis
            var theirs = Rocket();
            Put(theirs, "fin_7", "tank_2", "1,8,0");
            Put(theirs, "lamp_8", "fin_7", "1.5,8,0");

            foreach (var merged in new[] { Merge(Rocket(), mine, theirs), Merge(Rocket(), theirs, mine) })
            {
                AssertNear(new[] { 0, 8, 4d }, Part(merged, "fin_7")["pos"]);
                AssertNear(new[] { 0, 8, 3.5 }, Part(merged, "lamp_8")["pos"]);
                AssertNear(new[] { 0, 0.7071, 0, 0.7071 }, Part(merged, "fin_7")["rot"]);
                Assert.AreEqual("0,6,5", Part(merged, "engine_3")["pos"], "It has moved with the tank already");
            }
        }

        [TestMethod]
        public void OfTwoValuesForTheSameThingTheLaterOneStays()
        {
            var mine = Rocket();
            Set(mine, "engine_3", "istg", "4");
            mine.Values[0] = new KeyValuePair<string, string>("ship", "Mine");
            var theirs = Rocket();
            theirs.Values[0] = new KeyValuePair<string, string>("ship", "Theirs");
            theirs.Values[1] = new KeyValuePair<string, string>("type", "SPH");

            var merged = Merge(Rocket(), mine, theirs);

            Assert.AreEqual("Mine", merged["ship"]);
            Assert.AreEqual("SPH", merged["type"]);
        }

        /// <summary>Half of the one order and half of the other would separate the wrong parts in flight.</summary>
        [TestMethod]
        public void TheStagesComeFromOnePlayer()
        {
            var mine = Rocket();
            Set(mine, "engine_3", "istg", "4");
            var theirs = Rocket();
            Set(theirs, "engine_3", "istg", "9");
            Set(theirs, "pod_1", "istg", "2");
            Put(theirs, "booster_9", "tank_2", "1,8,0");
            Set(theirs, "booster_9", "istg", "8");

            var merged = Merge(Rocket(), mine, theirs);

            Assert.AreEqual("4", Part(merged, "engine_3")["istg"]);
            Assert.AreEqual("0", Part(merged, "pod_1")["istg"]);
            Assert.AreEqual("8", Part(merged, "booster_9")["istg"], "A new part has only this one");
            Assert.AreEqual("9", Part(Merge(Rocket(), Rocket(), theirs), "engine_3")["istg"]);
        }

        [TestMethod]
        public void OfTwoPartsOnOneNodeOursHasNoPlace()
        {
            var mine = Rocket();
            Remove(mine, "engine_3");
            var common = CraftNode.Parse(mine.ToString());
            PutBelow(mine, "nuke_7", "tank_2");
            Put(mine, "fin_9", "nuke_7", "1,6,0");
            var theirs = CraftNode.Parse(common.ToString());
            PutBelow(theirs, "spark_8", "tank_2");

            var merge = new CraftMerge(common.ToString(), mine.ToString(), theirs.ToString());

            CollectionAssert.AreEquivalent(new[] { "pod_1", "tank_2", "spark_8" }, Ids(CraftNode.Parse(merge.Craft)));
            CollectionAssert.AreEqual(new[] { "nuke_7" }, merge.WithoutPlace.ToArray(), "The fin comes with it");
            Assert.IsTrue(Part(CraftNode.Parse(merge.Craft), "tank_2").All("attN").Contains("bottom,spark_8_0|-1|0"));
        }

        [TestMethod]
        public void ANewPartIsNotLostWhenTheOtherPlayerTakesAwayWhatItHangsOn()
        {
            var mine = Rocket();
            Put(mine, "fin_7", "engine_3", "1,6,0");
            var theirs = Rocket();
            Remove(theirs, "engine_3");
            CollectionAssert.AreEqual(new[] { "fin_7" }, new CraftMerge(Rocket().ToString(), mine.ToString(), theirs.ToString()).WithoutPlace.ToArray());
        }

        [TestMethod]
        public void TwoPartsThatPlayersPutOnEachOtherStayOnTheCraft()
        {
            var common = Rocket();
            Put(common, "fin_7", "tank_2", "1,8,0");
            Put(common, "lamp_8", "tank_2", "-1,8,0");
            CraftNode mine = CraftNode.Parse(common.ToString()), theirs = CraftNode.Parse(common.ToString());
            Remove(mine, "fin_7");
            Put(mine, "fin_7", "lamp_8", "-2,8,0");
            Remove(theirs, "lamp_8");
            Put(theirs, "lamp_8", "fin_7", "2,8,0");

            var merged = Merge(common, mine, theirs);

            CollectionAssert.AreEquivalent(Ids(common), Ids(merged));
            Assert.IsNull(CraftCheck.FindFault(merged.ToString().Replace("fin_", "fin_1"), _ => true));
        }

        [TestMethod]
        public void ACraftThatKspCannotLoadIsFound()
        {
            string Fault(Action<CraftNode> change, params string[] unknown)
            {
                var craft = Rocket();
                change(craft);
                return CraftCheck.FindFault(craft.ToString(), name => !unknown.Contains(name));
            }

            Assert.IsNull(Fault(_ => { }));
            Assert.AreEqual("it has no parts", Fault(c => c.Nodes.Clear()));
            Assert.AreEqual("your game does not have tank", Fault(_ => { }, "tank"));
            Assert.AreEqual("engine_3 is missing", Fault(c => c.Nodes.RemoveAll(n => n["part"] == "engine_3")));
            Assert.AreEqual("its parts do not hang together", Fault(c => Part(c, "tank_2").Values.RemoveAll(v => v.Key == "link")));
            Assert.AreEqual("its parts do not hang together", Fault(c => Part(c, "engine_3").Values.Add(new KeyValuePair<string, string>("link", "pod_1"))), "A circle");
            Assert.AreEqual("its parts do not hang together", Fault(c => Part(c, "pod_1").Values.Add(new KeyValuePair<string, string>("link", "engine_3"))));
            Assert.AreEqual("fin_8_9 is missing", Fault(c => Part(c, "pod_1").Values.Add(new KeyValuePair<string, string>("sym", "fin_8_9"))));
            Assert.AreEqual("the number of lamp_3 is wrong", Fault(c => Put(c, "lamp_3", "pod_1", "1,10,0")));
            Assert.AreEqual("A part without a place", Fault(c => Set(c, "pod_1", "pos", "NaN,1,2")));
            Assert.AreEqual("istg = x means nothing", Fault(c => Set(c, "engine_3", "istg", "x")));
            Assert.AreEqual("symMethod = Round means nothing", Fault(c => Part(c, "tank_2").Values.Add(new KeyValuePair<string, string>("symMethod", "Round"))));
            Assert.AreEqual("attN = bottom means nothing", Fault(c => Part(c, "tank_2").Values.Add(new KeyValuePair<string, string>("attN", "bottom"))));
            Assert.AreEqual("type = Hangar means nothing", Fault(c => c.Values[1] = new KeyValuePair<string, string>("type", "Hangar")));
        }

        [TestMethod]
        public void SettingsOfDifferentModulesOfOnePartBothStay()
        {
            var mine = Rocket();
            Module(mine, "engine_3", "ModuleEngines").Values.Add(new KeyValuePair<string, string>("thrustPercentage", "50"));
            var theirs = Rocket();
            Module(theirs, "engine_3", "ModuleGimbal").Values.Add(new KeyValuePair<string, string>("gimbalLock", "True"));

            var merged = Merge(Rocket(), mine, theirs);

            Assert.AreEqual("50", Module(merged, "engine_3", "ModuleEngines")["thrustPercentage"]);
            Assert.AreEqual("True", Module(merged, "engine_3", "ModuleGimbal")["gimbalLock"]);
        }

        /// <summary>KSP deletes the counterparts of a part that a player picks up, and makes them again when the player puts it down.</summary>
        [TestMethod]
        public void TheCounterpartsOfAHeldPartComeBackWithIt()
        {
            var before = Rocket();
            PutPair(before, "fin_7", "fin_9", "tank_2", 8);

            var craft = new SharedCraft("Ann", before.ToString());
            craft.Join("Bob");
            Assert.IsTrue(craft.Change("Ann", 1, Rocket().ToString(), new[] { "fin_7", "new_12" }));
            Assert.AreEqual(1, craft.HeldBy("Ann"));
            Assert.IsTrue(craft.Leave("Ann", out var lost));
            Assert.AreEqual(before.ToString(), craft.Craft);
            Assert.AreEqual(3, craft.Number);
            Assert.AreEqual(0, lost.Length);
        }

        [TestMethod]
        public void HeldPartsWithoutAPlaceAreNamedWhenTheirPlayerGoes()
        {
            var before = Rocket();
            Put(before, "fin_7", "engine_3", "1,6,0");
            Put(before, "lamp_8", "tank_2", "1,8,0");
            var craft = new SharedCraft("Ann", before.ToString());
            craft.Join("Bob");
            var without = Rocket();
            Remove(without, "engine_3");
            Assert.IsTrue(craft.Change("Ann", 1, without.ToString(), new[] { "engine_3", "fin_7", "lamp_8" }));
            PutBelow(without, "nuke_9", "tank_2");
            Assert.IsTrue(craft.Change("Bob", 2, without.ToString(), new string[0]));

            Assert.IsTrue(craft.Leave("Ann", out var lost));

            CollectionAssert.AreEquivalent(new[] { "pod_1", "tank_2", "nuke_9", "lamp_8" }, Ids(CraftNode.Parse(craft.Craft)));
            CollectionAssert.AreEquivalent(new[] { "engine_3", "fin_7" }, lost);
        }

        /// <summary>
        /// KSP deletes the counterpart when a player picks up one of a pair, and makes a new one with a new number for the new place.
        /// </summary>
        [TestMethod]
        [DataRow("fin_7", "fin_7")]
        [DataRow("fin_7", "fin_9")]
        public void APairThatBothMoveStaysAPair(string mineMoves, string theirsMove)
        {
            var common = Rocket();
            PutPair(common, "fin_7", "fin_9", "tank_2", 8);
            CraftNode Moved(string moved, string twin, double height)
            {
                var craft = CraftNode.Parse(common.ToString());
                Remove(craft, "fin_7");
                Remove(craft, "fin_9");
                PutPair(craft, moved, twin, "pod_1", height);
                return craft;
            }

            var merged = Merge(common, Moved(mineMoves, "fin_11", 10), Moved(theirsMove, "fin_12", 9));

            CollectionAssert.AreEquivalent(new[] { "pod_1", "tank_2", "engine_3", mineMoves, "fin_11" }, Ids(merged));
            Assert.AreEqual("fin_11", Part(merged, mineMoves).All("sym").Single());
            Assert.AreEqual(mineMoves, Part(merged, "fin_11").All("sym").Single());
            Assert.AreEqual("1,10,0", Part(merged, mineMoves)["pos"]);
        }

        [TestMethod]
        public void ANewRootIsTaken()
        {
            var mine = Rocket();
            // KSP turns the connection around when another part becomes the root, and leaves the order of the parts as it was.
            Part(mine, "pod_1").Values.RemoveAll(v => v.Key == "link");
            Part(mine, "tank_2").Values.Add(new KeyValuePair<string, string>("link", "pod_1"));
            var theirs = Rocket();
            Put(theirs, "fin_7", "engine_3", "1,6,0");

            foreach (var merged in new[] { Merge(Rocket(), mine, theirs), Merge(Rocket(), theirs, mine) })
            {
                CollectionAssert.AreEquivalent(new[] { "pod_1", "engine_3" }, Part(merged, "tank_2").All("link").ToArray());
                Assert.IsNull(CraftCheck.FindFault(merged.ToString(), _ => true));
                CollectionAssert.AreEquivalent(new[] { "pod_1", "tank_2", "engine_3", "fin_7" }, Ids(merged));
            }
        }

        private static CraftNode Merge(CraftNode common, CraftNode mine, CraftNode theirs) =>
            CraftNode.Parse(CraftMerge.Merge(common.ToString(), mine.ToString(), theirs.ToString()));

        private static CraftNode Rocket() => CraftNode.Parse(@"
ship = Rocket
type = VAB
PART
{
    part = pod_1
    pos = 0,10,0
    rot = 0,0,0,1
    istg = 0
    link = tank_2
    attN = bottom,tank_2_0|-1|0
    attN = top,Null_0_0|1|0
}
PART
{
    part = tank_2
    pos = 0,8,0
    rot = 0,0,0,1
    istg = 0
    link = engine_3
    attN = top,pod_1_0|1|0
    attN = bottom,engine_3_0|-1|0
}
PART
{
    part = engine_3
    pos = 0,6,0
    rot = 0,0,0,1
    istg = 1
    attN = top,tank_2_0|1|0
    MODULE
    {
        name = ModuleEngines
    }
    MODULE
    {
        name = ModuleGimbal
    }
}");

        private static string[] Ids(CraftNode craft) => craft.Nodes.Select(n => n["part"]).ToArray();

        private static CraftNode Part(CraftNode craft, string id) => craft.Nodes.Single(n => n["part"] == id);

        private static CraftNode Module(CraftNode craft, string id, string name) => Part(craft, id).Nodes.Single(n => n["name"] == name);

        private static void Put(CraftNode craft, string id, string parent, string position)
        {
            var values = Part(craft, parent).Values;
            values.Insert(values.FindLastIndex(v => v.Key == "istg" || v.Key == "link") + 1, new KeyValuePair<string, string>("link", id));
            var part = new CraftNode { Name = "PART" };
            foreach (var value in new[] { "part=" + id, "pos=" + position, "rot=0,0,0,1", "istg=0", $"srfN=srfAttach,{parent},,0|0|0,0|0|0,0|0|0" })
                part.Values.Add(new KeyValuePair<string, string>(value.Substring(0, value.IndexOf('=')), value.Substring(value.IndexOf('=') + 1)));
            craft.Nodes.Add(part);
        }

        private static void PutPair(CraftNode craft, string id, string twin, string parent, double height)
        {
            Put(craft, id, parent, $"1,{height},0");
            Put(craft, twin, parent, $"-1,{height},0");
            Part(craft, id).Values.Add(new KeyValuePair<string, string>("sym", twin));
            Part(craft, twin).Values.Add(new KeyValuePair<string, string>("sym", id));
        }

        private static void PutBelow(CraftNode craft, string id, string parent)
        {
            Put(craft, id, parent, "0,6,0");
            Part(craft, id).Values.RemoveAll(v => v.Key == "srfN");
            Part(craft, id).Values.Add(new KeyValuePair<string, string>("attN", $"top,{parent}_0|1|0"));
            var values = Part(craft, parent).Values;
            values[values.FindIndex(v => v.Value.StartsWith("bottom,"))] = new KeyValuePair<string, string>("attN", $"bottom,{id}_0|-1|0");
        }

        private static void Remove(CraftNode craft, string id)
        {
            craft.Nodes.Remove(Part(craft, id));
            foreach (var part in craft.Nodes)
                part.Values = part.Values.Where(v => v.Key != "link" || v.Value != id)
                    .Select(v => new KeyValuePair<string, string>(v.Key, v.Value.Replace($",{id}_", ",Null_0_"))).ToList();
        }

        private static void Set(CraftNode craft, string id, string key, string value)
        {
            var values = Part(craft, id).Values;
            values[values.FindIndex(v => v.Key == key)] = new KeyValuePair<string, string>(key, value);
        }

        private static void AssertNear(double[] expected, string actual)
        {
            var numbers = actual.Split(',').Select(n => double.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            Assert.IsTrue(expected.Zip(numbers, (a, b) => Math.Abs(a - b)).All(difference => difference < 0.001), $"{actual} instead of {string.Join(",", expected)}");
        }
    }
}
