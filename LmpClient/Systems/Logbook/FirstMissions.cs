using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpCommon.Missions;
using System.Collections.Generic;
using System.Linq;

namespace LmpClient.Systems.Logbook
{
    /// <summary>
    /// The missions to begin with and what this agency has done of them. The server ticks the steps off, see docs/design/first-missions.md
    /// </summary>
    public class FirstMissions : SubSystem<LogbookSystem>
    {
        private Dictionary<MissionId, Dictionary<int, MissionTick>> _ticks;

        private static FirstMissionText Text => LocalizationContainer.FirstMissionText;

        /// <summary>
        /// The first one that is not finished, or null
        /// </summary>
        public FirstMission Next => FirstMission.All.FirstOrDefault(m => Done(m) < m.Steps.Length);

        public int Done(FirstMission mission) => _ticks != null && _ticks.TryGetValue(mission.Id, out var steps) ? steps.Count : 0;

        /// <returns>Who did the step and when, or null</returns>
        public MissionTick Find(FirstMission mission, int step) =>
            _ticks != null && _ticks.TryGetValue(mission.Id, out var steps) && steps.TryGetValue(step, out var tick) ? tick : null;

        public void Set(FirstMission mission, int step, bool done) => System.MessageSender.SendTick(mission.Id, step, done);

        internal void Clear() => _ticks = null;

        /// <summary>
        /// The first news after joining only says how far the others are.
        /// </summary>
        internal void Received(MissionTick[] ticks)
        {
            var before = _ticks;
            _ticks = ticks.Where(t => FirstMission.Of(t.Mission) != null).GroupBy(t => t.Mission).ToDictionary(g => g.Key, g => g.ToDictionary(t => t.Step));
            if (before == null) return;

            foreach (var tick in _ticks.Values.SelectMany(steps => steps.Values).Where(t => !before.TryGetValue(t.Mission, out var steps) || !steps.ContainsKey(t.Step)))
            {
                var mission = FirstMission.Of(tick.Mission);
                LunaScreenMsg.PostScreenMessage(string.Format(Done(mission) == mission.Steps.Length ? Text.MissionDone : Text.StepDone,
                    Text.Of(mission.Id), Text.Of(mission.Steps[tick.Step].Deed), Done(mission), mission.Steps.Length), 10f, ScreenMessageStyle.UPPER_CENTER);
            }
        }

        /// <summary>
        /// What to do for a step, with the keys that this player has set
        /// </summary>
        public static string How(FirstMission mission, int step)
        {
            var keys = mission.Id == MissionId.Walk
                ? new[] { GameSettings.EVA_forward, GameSettings.EVA_left, GameSettings.EVA_back, GameSettings.EVA_right, GameSettings.WHEEL_THROTTLE_UP }
                : new[]
                {
                    GameSettings.LAUNCH_STAGES, GameSettings.SAS_TOGGLE, GameSettings.THROTTLE_FULL, GameSettings.THROTTLE_CUTOFF, GameSettings.MAP_VIEW_TOGGLE,
                    GameSettings.YAW_RIGHT, GameSettings.RCS_TOGGLE, GameSettings.LANDING_GEAR, GameSettings.EVA_Board
                };
            return string.Format(Text.How(mission, mission.Steps[step]), keys.Select(k => (object)k.name).ToArray());
        }
    }
}
