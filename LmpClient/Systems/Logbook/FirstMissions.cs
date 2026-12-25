using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.Agency;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Missions;
using System;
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
        private readonly Dictionary<MissionId, string> _science = new Dictionary<MissionId, string>();
        private readonly HashSet<MissionId> _tooLittle = new HashSet<MissionId>();

        private static FirstMissionText Text => LocalizationContainer.FirstMissionText;

        /// <summary>
        /// The first one that is not finished, or null
        /// </summary>
        public FirstMission Next => FirstMission.All.FirstOrDefault(m => Done(m) < Steps(m));

        /// <summary>
        /// How many steps the mission has in this game
        /// </summary>
        public static int Steps(FirstMission mission) => mission.StepsIn(ShipScience.IsNeeded);

        /// <summary>
        /// The science for the next ship as "12 of 20", or null
        /// </summary>
        public string Science(FirstMission mission) => _science.TryGetValue(mission.Id, out var science) ? science : null;

        public int Done(FirstMission mission) => _ticks != null && _ticks.TryGetValue(mission.Id, out var steps) ? steps.Keys.Count(s => s < Steps(mission)) : 0;

        /// <returns>Who did the step and when, or null</returns>
        public MissionTick Find(FirstMission mission, int step) =>
            _ticks != null && _ticks.TryGetValue(mission.Id, out var steps) && steps.TryGetValue(step, out var tick) ? tick : null;

        public void Set(FirstMission mission, int step, bool done) => System.MessageSender.SendTick(mission.Id, step, done);

        internal void Clear()
        {
            _ticks = null;
            _science.Clear();
            _tooLittle.Clear();
        }

        /// <summary>
        /// Ticks a step off in the moment when the science gets enough. So a step that a player has unticked stays so, also after joining again.
        /// </summary>
        internal void LookAtScience()
        {
            if (_ticks == null || !ShipScience.IsNeeded) return;

            foreach (var mission in FirstMission.All)
            {
                var step = Array.FindIndex(mission.Steps, s => s.NextShip != null);
                if (step < 0 || Find(mission, step) != null || !ShipScience.Look(mission.Steps[step].NextShip, out var has, out var needs)) continue;

                _science[mission.Id] = string.Format(Text.Progress, has.ToString("0.#"), needs.ToString("0.#"));
                if (has < needs) _tooLittle.Add(mission.Id);
                else if (_tooLittle.Remove(mission.Id)) Set(mission, step, true);
            }
        }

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
                LunaScreenMsg.PostScreenMessage(string.Format(Done(mission) == Steps(mission) ? Text.MissionDone : Text.StepDone,
                    Text.Of(mission.Id), Text.Of(mission.Steps[tick.Step]), Done(mission), Steps(mission)), 10f, ScreenMessageStyle.UPPER_CENTER);
            }
        }

        /// <summary>
        /// What to do for a step, with the keys that this player has set
        /// </summary>
        public static string How(FirstMission mission, int step)
        {
            var text = MissionKeys.Fill(Text.How(mission, mission.Steps[step]));
            return mission.Id == MissionId.Walk && mission.Steps[step].Deed == Deed.Science && SharesPlaces ? $"{text} {Text.PlacesOfOthers}" : text;
        }

        /// <summary>
        /// Several agencies with science of their own, but what one has found out is known to all of them
        /// </summary>
        private static bool SharesPlaces => !SettingsSystem.ServerSettings.AgencyExperimentsPerAgency && AgencySystem.Singleton.KnownAgencies.Values.Count(a => a.MemberUniqueIds.Length > 0) > 1;
    }
}
