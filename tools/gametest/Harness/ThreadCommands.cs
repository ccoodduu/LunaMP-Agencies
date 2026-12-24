using System;
using System.Threading;

namespace LmpTestHarness
{
    public static class ThreadCommands
    {
        /// <summary>
        /// KSP's maneuver tool stops a calculation that is over long ago, while others work in its thread, and then one that still runs.
        /// </summary>
        public static object StopCalculations()
        {
            var thread = 0;
            var calculated = new ManualResetEvent(false);
            var tool = new SafeAbortBackgroundWorker();
            tool.DoWork += (_, __) => { thread = Thread.CurrentThread.ManagedThreadId; calculated.Set(); };
            tool.RunWorkerAsync();
            if (!calculated.WaitOne(5000)) throw new TimeoutException("The calculation did not run");
            Thread.Sleep(200);

            var othersEnded = 0;
            var reused = new ManualResetEvent(false);
            for (var i = 0; i < 200; i++)
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    if (Thread.CurrentThread.ManagedThreadId != thread || reused.WaitOne(0))
                    {
                        Thread.Sleep(10);
                        return;
                    }
                    try
                    {
                        reused.Set();
                        Thread.Sleep(1000);
                    }
                    catch (ThreadAbortException)
                    {
                        othersEnded++;
                        Thread.ResetAbort();
                    }
                });
            }
            if (!reused.WaitOne(5000)) throw new TimeoutException("Nobody else worked in the thread, so this proves nothing");
            tool.Abort();
            Thread.Sleep(500);

            var stopped = new ManualResetEvent(false);
            var running = new ManualResetEvent(false);
            tool = new SafeAbortBackgroundWorker();
            tool.DoWork += (_, __) =>
            {
                try { running.Set(); Thread.Sleep(5000); }
                catch (ThreadAbortException) { stopped.Set(); }
            };
            tool.RunWorkerAsync();
            running.WaitOne(5000);
            tool.Abort();
            return new object[] { othersEnded, stopped.WaitOne(2000) };
        }
    }
}
