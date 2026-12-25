using LmpCommon;
using Server.Log;
using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace Server.System
{
    /// <summary>
    /// Changes of what the server stores, outside of the thread that receives them. The last change of a thing has to win, so all changes of
    /// the same one are done in the order in which they came. A few queues share all things, so the ids of old vessels take no memory.
    /// </summary>
    public class ChangesInOrder<TKey>
    {
        private const int Queues = 16;
        private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

        private readonly InOrder<Action>[] _queues;
        private readonly string _what;

        /// <param name="what">For the log, for example "a vessel"</param>
        public ChangesInOrder(string what)
        {
            _what = what;
            _queues = Enumerable.Range(0, Queues).Select(_ => new InOrder<Action>(change => change(), e => LunaLog.Error($"A change was not stored: {e}"))).ToArray();
        }

        public void Add(TKey key, Action change) => QueueOf(key).Add(() =>
        {
            try
            {
                change();
            }
            catch (Exception e)
            {
                LunaLog.Error($"A change of {_what} was not stored, {key}: {e}");
            }
        });

        /// <summary>The same for a task that has not started, for those who want to know when it is done</summary>
        public Task Add(TKey key, Task change)
        {
            Add(key, () =>
            {
                change.RunSynchronously(TaskScheduler.Default);
                if (change.IsFaulted) throw change.Exception;
            });
            return change;
        }

        /// <summary>Returns when everything about this is stored that came before. Never call it with a lock that a change needs</summary>
        internal bool WaitForAll(TKey key) => QueueOf(key).WaitForAll(Patience);

        /// <summary>The same for everything. False when it takes too long</summary>
        internal bool WaitForAll(TimeSpan limit)
        {
            var waited = Stopwatch.StartNew();
            return _queues.All(queue => queue.WaitForAll(limit > waited.Elapsed ? limit - waited.Elapsed : TimeSpan.Zero));
        }

        private InOrder<Action> QueueOf(TKey key) => _queues[(key.GetHashCode() & int.MaxValue) % Queues];
    }
}
