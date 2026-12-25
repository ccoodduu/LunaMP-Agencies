using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Logbook;
using LmpCommon.Message.Data.Logbook;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpClient.Systems.Logbook
{
    /// <summary>
    /// The goals of this player's agency and the mission log, see docs/design/goals-and-log.md. The server keeps both.
    /// </summary>
    public class LogbookSystem : MessageSystem<LogbookSystem, LogbookMessageSender, LogbookMessageHandler>
    {
        /// <summary>
        /// Enough to read back an evening, and little enough to draw in every frame
        /// </summary>
        private const int MaxEntries = 200;

        private readonly List<string> _log = new List<string>();

        public Goal[] Goals { get; private set; } = new Goal[0];

        /// <summary>
        /// Finished sentences with their date, newest first
        /// </summary>
        public IReadOnlyList<string> Log => _log;

        public FirstMissions Missions { get; } = new FirstMissions();

        public override string SystemName { get; } = nameof(LogbookSystem);

        protected override void OnEnabled()
        {
            base.OnEnabled();
            MessageSender.SendRequest();
            SetupRoutine(new RoutineDefinition(2000, RoutineExecution.Update, Missions.LookAtScience));
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            Goals = new Goal[0];
            _log.Clear();
            Missions.Clear();
        }

        public void Add(string text) => MessageSender.SendChange(GoalAction.Add, Guid.NewGuid(), text);
        public void Edit(Goal goal, string text) => MessageSender.SendChange(GoalAction.Edit, goal.Id, text);
        public void Tick(Goal goal, bool done) => MessageSender.SendChange(done ? GoalAction.Tick : GoalAction.Untick, goal.Id);
        public void Delete(Goal goal) => MessageSender.SendChange(GoalAction.Delete, goal.Id);

        internal void GoalsReceived(LogbookGoalsMsgData message) => Goals = message.Goals;

        /// <summary>
        /// KSP tells it only to the player who flew
        /// </summary>
        private static void TellDeaths(MissionLogEntry[] entries)
        {
            foreach (var deaths in entries.Where(e => e.Kind == MissionLogKind.Death && e.Player != SettingsSystem.CurrentSettings.PlayerName).GroupBy(e => e.Player))
                LunaScreenMsg.PostScreenMessage(string.Format(LocalizationContainer.LogbookWindowText.Death, deaths.Key, null, string.Join(", ", deaths.Select(d => d.Subject)), null, null, null),
                    8f, ScreenMessageStyle.UPPER_CENTER);
        }

        internal void EntriesReceived(LogbookEntriesMsgData message)
        {
            if (message.FromStart) _log.Clear();
            else TellDeaths(message.Entries);
            foreach (var entry in message.Entries)
                _log.Insert(0, $"{KSPUtil.PrintDateCompact(entry.Time, true)}: {entry.Describe(LocalizationContainer.LogbookWindowText)}");
            if (_log.Count > MaxEntries) _log.RemoveRange(MaxEntries, _log.Count - MaxEntries);
        }
    }
}
