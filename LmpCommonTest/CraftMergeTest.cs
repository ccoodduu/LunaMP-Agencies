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
            Assert.AreEqual("pod_1", Ids(merged)[0], "KSP takes the first part as the root");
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
            Set(theirs, "engine_3", "istg", "9");
            Set(theirs, "pod_1", "istg", "2");

            var merged = Merge(Rocket(), mine, theirs);

            Assert.AreEqual("4", Part(merged, "engine_3")["istg"]);
            Assert.AreEqual("2", Part(merged, "pod_1")["istg"]);
            Assert.AreEqual("Mine", merged["ship"]);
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

        [TestMethod]
        public void ANewRootComesFirst()
        {
            var mine = Rocket();
            // KSP turns the connection around when another part becomes the root.
            Part(mine, "pod_1").Values.RemoveAll(v => v.Key == "link");
            Part(mine, "tank_2").Values.Add(new KeyValuePair<string, string>("link", "pod_1"));
            var tank = Part(mine, "tank_2");
            mine.Nodes.Remove(tank);
            mine.Nodes.Insert(0, tank);
            var theirs = Rocket();
            Put(theirs, "fin_7", "engine_3", "1,6,0");

            foreach (var merged in new[] { Merge(Rocket(), mine, theirs), Merge(Rocket(), theirs, mine) })
            {
                Assert.AreEqual("tank_2", Ids(merged)[0]);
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
            Part(craft, parent).Values.Add(new KeyValuePair<string, string>("link", id));
            var part = new CraftNode { Name = "PART" };
            foreach (var value in new[] { "part=" + id, "pos=" + position, "rot=0,0,0,1", "istg=0", $"srfN=srfAttach,{parent},,0|0|0" })
                part.Values.Add(new KeyValuePair<string, string>(value.Substring(0, value.IndexOf('=')), value.Substring(value.IndexOf('=') + 1)));
            craft.Nodes.Add(part);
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
