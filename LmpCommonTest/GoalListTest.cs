using LmpCommon.Logbook;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;

namespace LmpCommonTest
{
    /// <summary>
    /// The rules of a list that several players change at the same time.
    /// </summary>
    [TestClass]
    public class GoalListTest
    {
        private readonly GoalList _list = new GoalList();

        private Guid Add(string text, string player = "Anna")
        {
            var id = Guid.NewGuid();
            Assert.IsTrue(_list.Apply(GoalAction.Add, id, text, player, 0));
            return id;
        }

        [TestMethod]
        public void AGoalIsAddedChangedTickedOffAndDeleted()
        {
            var id = Add("Land on the Mun");
            Assert.IsTrue(_list.Apply(GoalAction.Edit, id, "Land on Minmus", "Bob", 0));
            Assert.IsTrue(_list.Apply(GoalAction.Tick, id, "", "Bob", 500));
            var goal = _list.Goals.Single();
            Assert.AreEqual(("Land on Minmus", "Anna", true, "Bob", 500d), (goal.Text, goal.Player, goal.Done, goal.DoneBy, goal.DoneTime));

            Assert.IsTrue(_list.Apply(GoalAction.Untick, id, "", "Anna", 600));
            Assert.AreEqual((false, "", 0d), (goal.Done, goal.DoneBy, goal.DoneTime));
            Assert.IsTrue(_list.Apply(GoalAction.Delete, id, "", "Anna", 0));
            Assert.AreEqual(0, _list.Goals.Count);
        }

        [TestMethod]
        public void WhatSomebodyElseDidFirstIsNoChange()
        {
            var id = Add("Dock");
            _list.Apply(GoalAction.Tick, id, "", "Bob", 1);
            Assert.IsFalse(_list.Apply(GoalAction.Tick, id, "", "Anna", 2));
            Assert.AreEqual("Bob", _list.Goals.Single().DoneBy);
            Assert.IsFalse(_list.Apply(GoalAction.Add, id, "Again", "Anna", 0));
            _list.Apply(GoalAction.Delete, id, "", "Bob", 0);
            foreach (GoalAction action in new[] { GoalAction.Edit, GoalAction.Tick, GoalAction.Untick, GoalAction.Delete })
                Assert.IsFalse(_list.Apply(action, id, "Dock twice", "Anna", 0), action.ToString());
            Assert.IsFalse(_list.Apply((GoalAction)99, id, "x", "Anna", 0));
        }

        [TestMethod]
        public void ATextIsOneLineOfLimitedLengthAndNotEmpty()
        {
            Add(" Build\na\tstation ");
            Add(new string('x', 5000));
            Assert.AreEqual("Build a station", _list.Goals[0].Text);
            Assert.AreEqual(GoalList.MaxLength, _list.Goals[1].Text.Length);
            foreach (var empty in new[] { null, "", " \n " }) Assert.IsFalse(_list.Apply(GoalAction.Add, Guid.NewGuid(), empty, "Anna", 0));
            Assert.IsFalse(_list.Apply(GoalAction.Edit, _list.Goals[0].Id, " ", "Anna", 0));
        }

        [TestMethod]
        public void AListHasALimit()
        {
            for (var i = 0; i < GoalList.MaxGoals; i++) Add($"Goal {i}");
            Assert.IsFalse(_list.Apply(GoalAction.Add, Guid.NewGuid(), "One more", "Anna", 0));
        }
    }
}
