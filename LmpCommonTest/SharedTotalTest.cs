using LmpCommon.Agency;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommonTest
{
    [TestClass]
    public class SharedTotalTest
    {
        [TestMethod]
        public void TheOwnChangeShowsAtOnceAndCountsOnce()
        {
            var funds = new SharedTotal();
            Assert.IsFalse(funds.IsKnown);
            funds.Answer(1000, 0);
            funds.Change(-300);
            Assert.AreEqual(700, funds.Value);
            funds.Answer(700, 1);
            Assert.AreEqual(700, funds.Value);
        }

        [TestMethod]
        public void ATotalFromBeforeTheOwnChangeDoesNotUndoIt()
        {
            var funds = new SharedTotal();
            funds.Answer(1000, 0);
            funds.Change(-300);
            funds.Change(-50);
            funds.Answer(800, 0); // another member has paid 200
            Assert.AreEqual(450, funds.Value);
            funds.Answer(500, 1);
            Assert.AreEqual(450, funds.Value);
            funds.Answer(450, 2);
            Assert.AreEqual(450, funds.Value);
        }

        [TestMethod]
        public void WhatAGameSpendsBeforeItKnowsTheTotalCounts()
        {
            var funds = new SharedTotal();
            funds.Change(-300);
            funds.Answer(1000, 0);
            Assert.AreEqual(700, funds.Value);
        }

        /// <summary>Three members, and messages that take any time: in the end everybody has the total of the server, with every change in it.</summary>
        [TestMethod]
        public void AllMembersEndWithTheSameTotal()
        {
            for (var seed = 0; seed < 200; seed++)
            {
                var random = new Random(seed);
                var members = Enumerable.Range(0, 3).Select(_ => new SharedTotal()).ToArray();
                var toServer = members.Select(_ => new Queue<double>()).ToArray();
                var toMember = members.Select(_ => new Queue<(double Total, int Counted)>()).ToArray();
                var counted = new int[members.Length];
                double total = 5000, sum = 5000;
                foreach (var member in members) member.Answer(total, 0);

                for (var step = 0; step < 300 || toServer.Any(q => q.Count > 0) || toMember.Any(q => q.Count > 0); step++)
                {
                    var who = random.Next(members.Length);
                    switch (random.Next(3))
                    {
                        case 0 when step < 300:
                            var change = random.Next(-500, 500);
                            sum += change;
                            members[who].Change(change);
                            toServer[who].Enqueue(change);
                            break;
                        case 1 when toServer[who].Count > 0:
                            total += toServer[who].Dequeue();
                            counted[who]++;
                            for (var i = 0; i < members.Length; i++) toMember[i].Enqueue((total, counted[i]));
                            break;
                        case 2 when toMember[who].Count > 0:
                            var answer = toMember[who].Dequeue();
                            members[who].Answer(answer.Total, answer.Counted);
                            break;
                    }
                }

                Assert.AreEqual(sum, total);
                foreach (var member in members) Assert.AreEqual(sum, member.Value, $"seed {seed}");
            }
        }
    }
}
