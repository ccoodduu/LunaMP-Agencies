using System.Collections.Concurrent;
using LmpCommon.Message.Interface;
using System;
using System.Linq;

namespace LmpClient.Base
{
    public abstract class CachedConcurrentQueue<T, TD> where T : new() where TD : IMessageData
    {
        /// <summary>
        /// Enough to find the cause, and not so many that a change that comes twice a second fills the log
        /// </summary>
        private const int MaxFailuresInLog = 20;
        private static int _failures;

        protected static readonly ConcurrentBag<T> Cache = new ConcurrentBag<T>();
        protected ConcurrentQueue<T> Queue = new ConcurrentQueue<T>();

        public static int CacheSize => Cache.Count;
        public int Count => Queue.Count;
        public bool IsEmpty => Queue.IsEmpty;

        public virtual void Enqueue(TD msgData)
        {
            if (Cache.TryTake(out var cachedValue))
            {
                AssignFromMessage(cachedValue, msgData);
                Queue.Enqueue(cachedValue);
            }
            else
            {
                var newVal = new T();
                AssignFromMessage(newVal, msgData);
                Queue.Enqueue(newVal);
            }
        }

        public virtual bool TryDequeue(out T result)
        {
            return Queue.TryDequeue(out result);
        }

        /// <summary>
        /// Takes the next change and applies it. One that fails is logged and skipped: it is about a part of somebody else's vessel, and an exception here would
        /// end the connection of this player.
        /// </summary>
        public void ApplyNext(Action<T> apply)
        {
            if (!TryDequeue(out var change)) return;
            try
            {
                apply(change);
            }
            catch (Exception e)
            {
                if (++_failures <= MaxFailuresInLog)
                    LunaLog.LogError($"[LMP]: {typeof(T).Name} could not be applied ({string.Join(", ", typeof(T).GetFields().Select(f => $"{f.Name} {f.GetValue(change)}"))}): {e}");
            }
            finally
            {
                Recycle(change);
            }
        }

        public virtual bool TryPeek(out T result)
        {
            return Queue.TryPeek(out result);
        }

        public bool Any(Func<T, bool> condition) => Queue.Any(condition);

        public virtual void Clear()
        {
            while (!Queue.IsEmpty && Queue.TryDequeue(out _)) { }
        }

        public virtual void Recycle(T item)
        {
            if (item != null) Cache.Add(item);
        }

        protected abstract void AssignFromMessage(T value, TD msgData);
    }
}
