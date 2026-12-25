using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Missions
{
    public class MissionTick
    {
        public MissionId Mission;
        /// <summary>The number of the step in the mission</summary>
        public int Step;
        public string Players = string.Empty;
        /// <summary>Universal time</summary>
        public double Time;
    }

    /// <summary>
    /// The steps that one agency has done, and what its kerbals have done since they left home.
    /// </summary>
    public class MissionBook
    {
        public class Done
        {
            public string Players = string.Empty;
            public double Time;
        }

        public class Kerbal
        {
            public Deed Deeds;
            /// <summary>The launch from which the part around the kerbal comes</summary>
            public uint Ship;
        }

        /// <summary>
        /// By mission and step, with names: a later version can have more of them
        /// </summary>
        public Dictionary<string, Done> Steps = new Dictionary<string, Done>();
        public Dictionary<string, Kerbal> Kerbals = new Dictionary<string, Kerbal>();

        /// <summary>
        /// Takes what a flight did, and what it means for the kerbals aboard. Returns the steps that are new.
        /// </summary>
        public List<MissionTick> Fly(FlightNews news, Deed deeds, double time)
        {
            var isHome = news.IsAtKerbin && news.Stands;
            var after = Deed.None;
            foreach (var member in news.Crew)
            {
                if (!Kerbals.TryGetValue(member.Key, out var kerbal)) kerbal = new Kerbal { Ship = member.Value };
                if (news.Situation == "PRELAUNCH") kerbal.Deeds = Deed.None;
                if (!news.IsKerbal)
                {
                    if (news.IsInSpace && kerbal.Deeds.HasFlag(Deed.GoOutside)) deeds |= Deed.GetIn;
                    if (kerbal.Deeds.HasFlag(Deed.Dock) && kerbal.Ship != member.Value) deeds |= Deed.ChangeShip;
                    kerbal.Ship = member.Value;
                }

                if (isHome) after |= kerbal.Deeds;
                else kerbal.Deeds |= deeds;
                if (isHome || kerbal.Deeds == Deed.None) Kerbals.Remove(member.Key);
                else Kerbals[member.Key] = kerbal;
            }

            return Tick(deeds, after, news.Players, time);
        }

        /// <summary>
        /// Who died does not come home, also when KSP brings the kerbal back later.
        /// </summary>
        public void Lose(IEnumerable<string> kerbals)
        {
            foreach (var kerbal in kerbals) Kerbals.Remove(kerbal);
        }

        /// <param name="after">What the kerbals did who are home now</param>
        public List<MissionTick> Tick(Deed deeds, Deed after, IEnumerable<string> players, double time)
        {
            var ticks = new List<MissionTick>();
            var who = string.Join(", ", players);
            foreach (var mission in FirstMission.All)
                for (var i = 0; i < mission.Steps.Length; i++)
                {
                    var step = mission.Steps[i];
                    var isDone = step.Deed == Deed.ComeHome ? after.HasFlag(step.After) : deeds.HasFlag(step.Deed);
                    if (!isDone || Steps.ContainsKey(Name(mission, step))) continue;
                    Steps[Name(mission, step)] = new Done { Players = who, Time = time };
                    ticks.Add(new MissionTick { Mission = mission.Id, Step = i, Players = who, Time = time });
                }

            return ticks;
        }

        /// <summary>
        /// A player ticks or unticks a step by hand. Returns whether that changed something.
        /// </summary>
        public bool Set(MissionId id, int number, bool done, string player, double time)
        {
            var mission = FirstMission.Of(id);
            if (mission == null || number < 0 || number >= mission.Steps.Length) return false;
            var name = Name(mission, mission.Steps[number]);
            if (!done) return Steps.Remove(name);
            if (Steps.ContainsKey(name)) return false;
            Steps[name] = new Done { Players = player, Time = time };
            return true;
        }

        /// <summary>
        /// Only the steps that this version knows
        /// </summary>
        public MissionTick[] Ticks() => FirstMission.All.SelectMany(mission => mission.Steps.Select((step, i) => Steps.TryGetValue(Name(mission, step), out var done)
            ? new MissionTick { Mission = mission.Id, Step = i, Players = done.Players, Time = done.Time } : null)).Where(t => t != null).ToArray();

        private static string Name(FirstMission mission, MissionStep step) => $"{mission.Id}.{step.Deed}";
    }
}
