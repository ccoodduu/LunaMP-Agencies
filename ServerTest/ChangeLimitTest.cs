using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Utilities;
using System;
using System.Linq;

namespace ServerTest
{
    [TestClass]
    public class ChangeLimitTest
    {
        /// <summary>
        /// Somebody who tidies up may click fast. A flood is cut to one change per second, and does not touch other players.
        /// </summary>
        [TestMethod]
        public void SomeChangesAtOnceAndThenOnePerSecond()
        {
            var start = new DateTime(2026, 1, 1);
            var limit = new ChangeLimit(10, TimeSpan.FromSeconds(1));
            Assert.AreEqual(10, Enumerable.Range(0, 2000).Count(_ => limit.Allows("Ann", start)));
            Assert.IsTrue(limit.Allows("Bob", start));
            Assert.IsFalse(limit.Allows("Ann", start.AddSeconds(0.9)));
            Assert.AreEqual(3, Enumerable.Range(0, 2000).Count(_ => limit.Allows("Ann", start.AddSeconds(3))));
            Assert.AreEqual(10, Enumerable.Range(0, 2000).Count(_ => limit.Allows("Ann", start.AddMinutes(5))));
        }
    }
}
