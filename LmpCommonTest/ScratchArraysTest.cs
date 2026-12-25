using LmpCommon.Voice;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace LmpCommonTest
{
    [TestClass]
    public class ScratchArraysTest
    {
        [TestMethod]
        public void AnArrayIsUsedAgainAndEmptyInTheNextCall()
        {
            ScratchArrays.Begin();
            var first = ScratchArrays.New<int>(10);
            var second = ScratchArrays.New<int>(10);
            Assert.AreNotSame(first, second, "one array for two at the same time");
            first[3] = second[3] = 7;
            ScratchArrays.End();

            ScratchArrays.Begin();
            var again = ScratchArrays.New<int>(10);
            ScratchArrays.End();
            Assert.IsTrue(ReferenceEquals(again, first) || ReferenceEquals(again, second), "a new array in every call");
            Assert.IsTrue(again.All(i => i == 0), "still what was in it before");
            Assert.AreNotSame(ScratchArrays.New<int>(10), again, "an array that somebody may keep comes from the pool");
        }

        /// <summary>
        /// One player says something while others are heard: the codec runs in several threads at the same time.
        /// </summary>
        [TestMethod]
        public void ThreadsDoNotShareArrays()
        {
            const int threads = 4, calls = 2000, arrays = 5;
            var seen = new HashSet<short[]>[threads];
            var mixed = 0;
            using var together = new Barrier(threads);
            var running = Enumerable.Range(0, threads).Select(me => new Thread(() =>
            {
                seen[me] = new HashSet<short[]>();
                together.SignalAndWait();
                for (var call = 0; call < calls; call++)
                {
                    ScratchArrays.Begin();
                    var mine = Enumerable.Range(0, arrays).Select(_ => ScratchArrays.New<short>(64)).ToList();
                    foreach (var array in mine)
                    {
                        if (array.Any(value => value != 0)) Interlocked.Increment(ref mixed);
                        for (var i = 0; i < array.Length; i++) array[i] = (short)(me + 1);
                    }

                    if (mine.Any(array => array.Any(value => value != me + 1))) Interlocked.Increment(ref mixed);
                    seen[me].UnionWith(mine);
                    ScratchArrays.End();
                }
            })).ToList();
            running.ForEach(thread => thread.Start());
            running.ForEach(thread => thread.Join());

            Assert.AreEqual(0, mixed, "somebody else wrote into an array");
            foreach (var arraysOfOne in seen) Assert.AreEqual(arrays, arraysOfOne.Count, "a thread takes new arrays, or those of another one");
            Assert.AreEqual(threads * arrays, seen.SelectMany(arraysOfOne => arraysOfOne).Distinct().Count());
        }
    }
}
