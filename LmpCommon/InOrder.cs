using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace LmpCommon
{
    /// <summary>
    /// Handles items outside of the thread that adds them, but one after the other and in the order in which they were added. An item that
    /// fails does not stop the ones after it.
    /// </summary>
    public class InOrder<T>
    {
        private struct Entry
        {
            public T Item;
            /// <summary>Somebody waits until everything before this entry is handled. Then there is no item.</summary>
            public ManualResetEventSlim Reached;
        }

        private readonly ConcurrentQueue<Entry> _waiting = new ConcurrentQueue<Entry>();
        private readonly Action<T> _handle;
        private readonly Action<Exception> _failed;
        private int _isBusy;

        public InOrder(Action<T> handle, Action<Exception> failed)
        {
            _handle = handle;
            _failed = failed;
        }

        public void Add(T item)
        {
            _waiting.Enqueue(new Entry { Item = item });
            Start();
        }

        /// <summary>
        /// Returns when everything is handled that was added before, or false when that takes too long. Never call it while an item is handled
        /// </summary>
        public bool WaitForAll(TimeSpan limit)
        {
            if (_waiting.IsEmpty && Volatile.Read(ref _isBusy) == 0) return true;

            var reached = new ManualResetEventSlim();
            _waiting.Enqueue(new Entry { Reached = reached });
            Start();
            return reached.Wait(limit);
        }

        /// <summary>Forgets what is not handled yet.</summary>
        public void Clear()
        {
            while (_waiting.TryDequeue(out var entry)) entry.Reached?.Set();
        }

        private void Start()
        {
            if (Interlocked.Exchange(ref _isBusy, 1) == 0) Task.Run(HandleWaiting);
        }

        private void HandleWaiting()
        {
            try
            {
                while (_waiting.TryDequeue(out var entry))
                    if (entry.Reached != null) entry.Reached.Set();
                    else Handle(entry.Item);
            }
            finally
            {
                // Also when the thread is aborted. Without this nothing would ever be handled again.
                Interlocked.Exchange(ref _isBusy, 0);
                if (!_waiting.IsEmpty) Start();
            }
        }

        private void Handle(T item)
        {
            try
            {
                _handle(item);
            }
            catch (Exception e)
            {
                _failed(e);
            }
        }
    }
}
