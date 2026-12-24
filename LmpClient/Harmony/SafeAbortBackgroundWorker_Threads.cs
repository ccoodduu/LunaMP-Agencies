using HarmonyLib;
using System.ComponentModel;
using System.Threading;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// KSP's maneuver tool calculates in a thread of the pool and ends that thread to stop a calculation. It never forgets the thread when the
    /// calculation is done, so later it ends whatever works there: a connection attempt, or a message of another player. Mono throws the
    /// abort again after every catch in that thread from then on.
    /// </summary>
    [HarmonyPatch(typeof(SafeAbortBackgroundWorker))]
    public class SafeAbortBackgroundWorker_Threads
    {
        [HarmonyPostfix]
        [HarmonyPatch("OnDoWork")]
        private static void PostfixOnDoWork(DoWorkEventArgs e, ref Thread ___workerThread)
        {
            if (Interlocked.Exchange(ref ___workerThread, null) != null || e.Cancel) return;

            //The end was asked for in this very moment, so it must still find us here
            try { Thread.Sleep(Timeout.Infinite); }
            catch (ThreadAbortException) { Thread.ResetAbort(); }
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(SafeAbortBackgroundWorker.Abort))]
        private static bool PrefixAbort(ref Thread ___workerThread, ref bool __result)
        {
            var thread = Interlocked.Exchange(ref ___workerThread, null);
            thread?.Abort();
            __result = thread != null;
            return false;
        }
    }
}
