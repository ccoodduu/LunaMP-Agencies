using LmpCommon;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;

namespace LmpCommonTest
{
    [TestClass]
    public class InOrderTest
    {
        private const int Many = 20000;

        [TestMethod]
        public void EverythingIsHandledOnceInTheOrderInWhichItCame()
        {
            var handled = new ConcurrentQueue<int>();
            int atOnce = 0, mostAtOnce = 0;
            var inOrder = new InOrder<int>(i =>
            {
                mostAtOnce = Math.Max(mostAtOnce, Interlocked.Increment(ref atOnce));
                handled.Enqueue(i);
                Interlocked.Decrement(ref atOnce);
            }, e => Assert.Fail(e.Message));

            for (var i = 0; i < Many; i++)
            {
                inOrder.Add(i);
                if (i % 100 == 0) Thread.Yield(); // so that it often runs out of items and has to start again
            }

            WaitFor(() => handled.Count == Many);
            CollectionAssert.AreEqual(Enumerable.Range(0, Many).ToArray(), handled.ToArray());
            Assert.AreEqual(1, mostAtOnce);
        }

        [TestMethod]
        public void AnItemThatFailsDoesNotStopTheOthers()
        {
            var handled = new ConcurrentQueue<int>();
            var errors = new ConcurrentQueue<string>();
            var inOrder = new InOrder<int>(i =>
            {
                if (i % 3 == 0) throw new InvalidOperationException($"number {i}");
                handled.Enqueue(i);
            }, e => errors.Enqueue(e.Message));

            for (var i = 0; i < 100; i++) inOrder.Add(i);

            WaitFor(() => handled.Count + errors.Count == 100);
            CollectionAssert.AreEqual(Enumerable.Range(0, 100).Where(i => i % 3 != 0).ToArray(), handled.ToArray());
            CollectionAssert.AreEqual(Enumerable.Range(0, 100).Where(i => i % 3 == 0).Select(i => $"number {i}").ToArray(), errors.ToArray());
        }

        /// <summary>As when the thread is aborted: nothing after the item is run by that thread.</summary>
        [TestMethod]
        public void ItGoesOnAfterItsThreadEnded()
        {
            var handled = new ConcurrentQueue<int>();
            var hasFailed = new ManualResetEventSlim();
            var inOrder = new InOrder<int>(i =>
            {
                if (i == 1) throw new InvalidOperationException();
                handled.Enqueue(i);
            }, e =>
            {
                hasFailed.Set();
                throw e;
            });

            inOrder.Add(1);
            Assert.IsTrue(hasFailed.Wait(10000));
            Thread.Sleep(100);
            for (var i = 2; i < 10; i++) inOrder.Add(i);

            WaitFor(() => handled.Count == 8);
            CollectionAssert.AreEqual(Enumerable.Range(2, 8).ToArray(), handled.ToArray());
        }

        private static void WaitFor(Func<bool> condition) => Assert.IsTrue(SpinWait.SpinUntil(condition, 10000), "it stopped before the end");
    }
}
