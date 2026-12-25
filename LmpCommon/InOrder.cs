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
        private readonly ConcurrentQueue<T> _waiting = new ConcurrentQueue<T>();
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
            _waiting.Enqueue(item);
            if (Interlocked.Exchange(ref _isBusy, 1) == 0) Task.Run(HandleWaiting);
        }

        private void HandleWaiting()
        {
            do
            {
                try
                {
                    while (_waiting.TryDequeue(out var item)) Handle(item);
                }
                finally
                {
                    // Also when the thread is aborted or the error cannot be told: then the next item starts a new one.
                    Interlocked.Exchange(ref _isBusy, 0);
                }
            } while (!_waiting.IsEmpty && Interlocked.Exchange(ref _isBusy, 1) == 0);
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
