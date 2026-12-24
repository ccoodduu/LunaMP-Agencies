using System;
using System.Collections.Generic;

namespace LmpCommon.Voice
{
    /// <summary>
    /// Arrays that are only needed until the end of a call, and are used again in the next one. Each thread has its own.
    /// </summary>
    public static class ScratchArrays
    {
        private abstract class Pool
        {
            public abstract void TakeBack();
        }

        private sealed class Pool<T> : Pool
        {
            [ThreadStatic] public static Pool<T> Mine;

            private readonly Dictionary<int, Stack<T[]>> _free = new Dictionary<int, Stack<T[]>>();
            private readonly List<T[]> _given = new List<T[]>();

            public T[] Give(int length)
            {
                T[] array;
                if (_free.TryGetValue(length, out var free) && free.Count > 0) Array.Clear(array = free.Pop(), 0, length);
                else array = new T[length];
                _given.Add(array);
                return array;
            }

            public override void TakeBack()
            {
                foreach (var array in _given)
                {
                    if (!_free.TryGetValue(array.Length, out var free)) _free[array.Length] = free = new Stack<T[]>();
                    free.Push(array);
                }

                _given.Clear();
            }
        }

        [ThreadStatic] private static List<Pool> _pools;
        [ThreadStatic] private static bool _running;

        /// <summary>
        /// From now on <see cref="New{T}"/> gives arrays that belong to this thread until <see cref="End"/>.
        /// </summary>
        public static void Begin() => _running = true;

        public static void End()
        {
            _running = false;
            if (_pools == null) return;
            foreach (var pool in _pools) pool.TakeBack();
        }

        /// <summary>
        /// An array full of zeros. Outside of <see cref="Begin"/> and <see cref="End"/> one that the caller may keep.
        /// </summary>
        public static T[] New<T>(int length)
        {
            if (!_running) return new T[length];

            var pool = Pool<T>.Mine;
            if (pool == null)
            {
                Pool<T>.Mine = pool = new Pool<T>();
                (_pools ?? (_pools = new List<Pool>())).Add(pool);
            }

            return pool.Give(length);
        }
    }
}
