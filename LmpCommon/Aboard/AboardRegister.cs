using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace LmpCommon.Aboard
{
    /// <summary>
    /// Who is aboard which vessel. Everybody aboard reports at least once a second, so a player who stopped is not aboard any more:
    /// the report that a player left can arrive before an older one.
    /// </summary>
    public class AboardRegister
    {
        public static readonly TimeSpan ForgetAfter = TimeSpan.FromSeconds(10);

        private readonly ConcurrentDictionary<string, KeyValuePair<Guid, DateTime>> _reports = new ConcurrentDictionary<string, KeyValuePair<Guid, DateTime>>();

        public void Report(string playerName, Guid vesselId, DateTime now) => _reports[playerName] = new KeyValuePair<Guid, DateTime>(vesselId, now);

        public bool IsAboard(string playerName, Guid vesselId, DateTime now) =>
            _reports.TryGetValue(playerName, out var report) && report.Key == vesselId && now - report.Value < ForgetAfter;

        public bool Remove(string playerName, out Guid vesselId)
        {
            var known = _reports.TryRemove(playerName, out var report);
            vesselId = report.Key;
            return known;
        }
    }
}
