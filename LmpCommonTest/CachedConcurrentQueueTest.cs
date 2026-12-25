using LmpClient.Base;
using LmpCommon.Message.Interface;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;

namespace LmpCommonTest
{
    [TestClass]
    public class CachedConcurrentQueueTest
    {
        public class Change
        {
            public int Number;
        }

        private class Changes : CachedConcurrentQueue<Change, IMessageData>
        {
            private int _number;

            protected override void AssignFromMessage(Change value, IMessageData msgData) => value.Number = ++_number;
        }

        /// <summary>
        /// The exception would end the connection of the player, for one engine of somebody else's rocket.
        /// </summary>
        [TestMethod]
        public void OneChangeThatFailsDoesNotStopTheOthers()
        {
            var changes = new Changes();
            for (var i = 0; i < 3; i++) changes.Enqueue(null);
            var applied = new List<int>();
            var before = Changes.CacheSize;

            while (changes.TryPeek(out _))
                changes.ApplyNext(change =>
                {
                    if (change.Number == 2) throw new NullReferenceException();
                    applied.Add(change.Number);
                });

            CollectionAssert.AreEqual(new[] { 1, 3 }, applied);
            Assert.AreEqual(before + 3, Changes.CacheSize, "all of them are used again");
        }
    }
}
