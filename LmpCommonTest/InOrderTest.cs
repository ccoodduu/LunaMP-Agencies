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
        private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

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

        /// <summary>As when the thread is aborted: the exception ends what runs in the thread.</summary>
        [TestMethod]
        public void ItGoesOnAfterItsThreadEnded()
        {
            var handled = new ConcurrentQueue<int>();
            var isHandling = new ManualResetEventSlim();
            var mayFail = new ManualResetEventSlim();
            var inOrder = new InOrder<int>(i =>
            {
                if (i == 1)
                {
                    isHandling.Set();
                    mayFail.Wait();
                    throw new InvalidOperationException();
                }
                handled.Enqueue(i);
            }, e => throw e);

            inOrder.Add(1);
            isHandling.Wait();
            for (var i = 2; i < 10; i++) inOrder.Add(i);
            mayFail.Set();
            WaitFor(() => handled.Count == 8); // also when nothing new comes

            for (var i = 10; i < 20; i++) inOrder.Add(i);
            WaitFor(() => handled.Count == 18);
            CollectionAssert.AreEqual(Enumerable.Range(2, 18).ToArray(), handled.ToArray());
        }

        [TestMethod]
        public void WhoWaitsSeesEverythingThatCameBefore()
        {
            var handled = 0;
            var inOrder = new InOrder<int>(i =>
            {
                if (i % 10 == 0) Thread.Sleep(1);
                handled++;
            }, e => Assert.Fail(e.Message));

            Assert.IsTrue(inOrder.WaitForAll(Patience));
            for (var i = 1; i <= 300; i++)
            {
                inOrder.Add(i);
                if (i % 3 != 0) continue;
                Assert.IsTrue(inOrder.WaitForAll(Patience));
                Assert.AreEqual(i, handled);
            }
        }

        [TestMethod]
        public void NobodyWaitsLongerThanTheLimit()
        {
            var goOn = new ManualResetEventSlim();
            var inOrder = new InOrder<int>(i => goOn.Wait(), e => Assert.Fail(e.Message));
            inOrder.Add(1);
            Assert.IsFalse(inOrder.WaitForAll(TimeSpan.FromMilliseconds(50)));
            goOn.Set();
            Assert.IsTrue(inOrder.WaitForAll(Patience));
        }

        [TestMethod]
        public void WhatIsForgottenIsNotHandledAndNobodyWaitsForIt()
        {
            var handled = new ConcurrentQueue<int>();
            var isHandling = new ManualResetEventSlim();
            var goOn = new ManualResetEventSlim();
            var inOrder = new InOrder<int>(i =>
            {
                handled.Enqueue(i);
                isHandling.Set();
                goOn.Wait();
            }, e => Assert.Fail(e.Message));

            inOrder.Add(1);
            isHandling.Wait();
            inOrder.Add(2);
            var waits = System.Threading.Tasks.Task.Run(() => inOrder.WaitForAll(Patience));
            Thread.Sleep(100);
            inOrder.Clear();
            Assert.IsTrue(waits.Wait(10000));
            goOn.Set();

            inOrder.Add(3);
            Assert.IsTrue(inOrder.WaitForAll(Patience));
            CollectionAssert.AreEqual(new[] { 1, 3 }, handled.ToArray());
        }

        private static void WaitFor(Func<bool> condition) => Assert.IsTrue(SpinWait.SpinUntil(condition, 10000), "it stopped before the end");
    }
}
