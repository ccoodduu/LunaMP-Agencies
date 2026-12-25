using LmpCommon;
using Server.Log;
using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;

namespace Server.System
{
    /// <summary>
    /// Changes of what the server stores, outside of the thread that receives them. The last change of a thing has to win, so all changes of
    /// the same one are done in the order in which they came.
    /// </summary>
    public class ChangesInOrder<TKey>
    {
        private readonly ConcurrentDictionary<TKey, InOrder<Action>> _changes = new ConcurrentDictionary<TKey, InOrder<Action>>();
        private readonly string _what;

        /// <param name="what">For the log, for example "a vessel"</param>
        public ChangesInOrder(string what) => _what = what;

        public void Add(TKey key, Action change) => _changes.GetOrAdd(key, k =>
            new InOrder<Action>(c => c(), e => LunaLog.Error($"A change of {_what} was not stored, {k}: {e}"))).Add(change);

        /// <summary>The same for a task that has not started, for those who want to know when it is done</summary>
        public Task Add(TKey key, Task change)
        {
            Add(key, () => change.RunSynchronously(TaskScheduler.Default));
            return change;
        }

        /// <summary>Returns when everything is stored that came before. Never call it with a lock that a change needs</summary>
        internal void WaitForAll(TKey key)
        {
            if (_changes.TryGetValue(key, out var changes)) changes.WaitForAll();
        }
    }
}
