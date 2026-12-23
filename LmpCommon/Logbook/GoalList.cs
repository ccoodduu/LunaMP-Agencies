using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Logbook
{
    public enum GoalAction : byte { Add, Edit, Tick, Untick, Delete }

    public class Goal
    {
        public Guid Id;
        public string Text = string.Empty;
        /// <summary>Who added it</summary>
        public string Player = string.Empty;
        public bool Done;
        /// <summary>Who ticked it off, or empty</summary>
        public string DoneBy = string.Empty;
        /// <summary>Universal time at which it was ticked off</summary>
        public double DoneTime;
    }

    /// <summary>
    /// The goals of one agency, in the order in which they were added.
    /// </summary>
    public class GoalList
    {
        public const int MaxGoals = 100;
        public const int MaxLength = 200;

        public List<Goal> Goals = new List<Goal>();

        /// <summary>
        /// Returns whether the list changed. Somebody else may have deleted the goal in the meantime.
        /// </summary>
        public bool Apply(GoalAction action, Guid id, string text, string player, double time)
        {
            var goal = Goals.FirstOrDefault(g => g.Id == id);
            text = OneLine(text);
            switch (action)
            {
                case GoalAction.Add:
                    if (goal != null || id == Guid.Empty || text.Length == 0 || Goals.Count >= MaxGoals) return false;
                    Goals.Add(new Goal { Id = id, Text = text, Player = player });
                    return true;
                case GoalAction.Edit:
                    if (goal == null || text.Length == 0 || goal.Text == text) return false;
                    goal.Text = text;
                    return true;
                case GoalAction.Tick:
                case GoalAction.Untick:
                    var done = action == GoalAction.Tick;
                    if (goal == null || goal.Done == done) return false;
                    goal.Done = done;
                    goal.DoneBy = done ? player : string.Empty;
                    goal.DoneTime = done ? time : 0;
                    return true;
                case GoalAction.Delete:
                    return goal != null && Goals.Remove(goal);
                default:
                    return false;
            }
        }

        private static string OneLine(string text)
        {
            var line = new string((text ?? string.Empty).Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
            return line.Length > MaxLength ? line.Substring(0, MaxLength) : line;
        }
    }
}
