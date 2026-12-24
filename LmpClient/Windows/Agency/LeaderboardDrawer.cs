using System;
using System.Linq;
using LmpCommon.Agency;
using LmpClient.Systems.Agency;
using UnityEngine;

namespace LmpClient.Windows.Agency
{
    public partial class AgencyWindow
    {
        private static Guid _firstsAgency;
        private static bool _firstsTimeline;
        private static void DrawLeaderboardTab()
        {
            if (_firstsTimeline || _firstsAgency != Guid.Empty)
            {
                if (GUILayout.Button(Text.BackToLeaderboard)) { _firstsTimeline = false; _firstsAgency = Guid.Empty; }
                GUILayout.Label(_firstsTimeline ? Text.AllFirsts : Text.AgencyFirsts);
                _leaderboardScrollPos = GUILayout.BeginScrollView(_leaderboardScrollPos);
                var entries = AgencySystem.Singleton.KnownAgencies.Values.Where(a => !a.IsSolo && (_firstsTimeline || a.Id == _firstsAgency))
                    .SelectMany(a => a.FirstAchievements.Select(f => new { Agency = a, First = f }))
                    .OrderBy(e => e.First.UtcTicks).ThenBy(e => e.First.Key, StringComparer.Ordinal).ThenBy(e => e.Agency.Id).ToArray();
                if (entries.Length == 0) GUILayout.Label(Text.NoFirsts);
                foreach (var entry in entries) DrawFirst(entry.Agency, entry.First);
                GUILayout.EndScrollView();
                return;
            }
            GUILayout.Label(Text.SortBy);
            _leaderboardSort = GUILayout.Toolbar(_leaderboardSort, _leaderboardSortLabels);
            if (GUILayout.Button(Text.Timeline)) _firstsTimeline = true;
            var rows = AgencySystem.Singleton.KnownAgencies.Values.Where(a => !a.IsSolo).ToArray();
            switch (_leaderboardSort)
            {
                case 0: rows = rows.OrderByDescending(a => a.FirstAchievementsCount).ThenByDescending(a => a.Funds).ThenBy(a => a.Id).ToArray(); break;
                case 1: rows = rows.OrderByDescending(a => a.Funds).ThenBy(a => a.Id).ToArray(); break;
                case 2: rows = rows.OrderByDescending(a => a.Science).ThenBy(a => a.Id).ToArray(); break;
                case 3: rows = rows.OrderByDescending(a => a.VesselsLaunched).ThenBy(a => a.Id).ToArray(); break;
            }
            _leaderboardScrollPos = GUILayout.BeginScrollView(_leaderboardScrollPos);
            for (var i = 0; i < rows.Length; i++)
            {
                var a = rows[i];
                GUILayout.BeginVertical(GUI.skin.box);
                DrawIdentityLabel(a.Id, a.Id == AgencySystem.Singleton.MyAgencyId ? string.Format(Text.RankYou, i + 1, a.Name) : (i + 1) + ". " + a.Name);
                GUILayout.Label(string.Format(Text.Balances, a.Funds, a.Science, a.VesselsLaunched));
                if (GUILayout.Button(string.Format(Text.FirstsDetails, a.FirstAchievementsCount))) _firstsAgency = a.Id;
                GUILayout.EndVertical();
            }
            GUILayout.EndScrollView();
        }
        private static void DrawFirst(AgencyInfo agency, FirstAchievement first)
        {
            GUILayout.BeginVertical(GUI.skin.box);
            DrawIdentityLabel(agency.Id, AchievementWire.ReadableName(first.Key) + " - " + agency.Name);
            var validDate = first.UtcTicks > 0 && first.UtcTicks <= DateTime.MaxValue.Ticks;
            GUILayout.Label(string.Format(Text.Awarded, validDate ? new DateTime(first.UtcTicks, DateTimeKind.Utc).ToString("yyyy-MM-dd HH:mm:ss 'UTC'") : Text.Unknown));
            var details = first.Details;
            GUILayout.Label(string.Format(Text.GameTime, details?.UniversalTime != null ? KSPUtil.PrintDate(details.UniversalTime.Value, true, true) : Text.Unknown));
            GUILayout.Label(string.Format(Text.VesselWas, string.IsNullOrEmpty(details?.VesselName) ? Text.Unknown : details.VesselName));
            var crew = details?.CrewNames == null ? Text.Unknown : details.CrewNames.Length == 0 ? Text.Uncrewed : string.Join(", ", details.CrewNames);
            GUILayout.Label(string.Format(details?.CrewTruncated == true ? Text.CrewWasLarger : Text.CrewWas, crew, details?.CrewNames?.Length));
            GUILayout.EndVertical();
        }
    }
}
