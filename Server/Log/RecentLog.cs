using System.Collections.Concurrent;
using System.Collections.Generic;

namespace Server.Log
{
    /// <summary>
    /// The last lines of the log, for the website.
    /// </summary>
    public static class RecentLog
    {
        private const int MaxLines = 200;
        private static readonly ConcurrentQueue<string> Queue = new ConcurrentQueue<string>();

        public static IReadOnlyCollection<string> Lines => Queue.ToArray();

        public static void Add(string line)
        {
            Queue.Enqueue(line);
            while (Queue.Count > MaxLines) Queue.TryDequeue(out _);
        }
    }
}
