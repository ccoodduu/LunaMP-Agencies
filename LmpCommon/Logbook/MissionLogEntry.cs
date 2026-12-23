using System;

namespace LmpCommon.Logbook
{
    public enum MissionLogKind : byte { Launch, Docking, Landing, Height, Speed, Death }

    /// <summary>
    /// One thing that happened. It is data, so that every game can tell it in its own language.
    /// </summary>
    public class MissionLogEntry
    {
        public MissionLogKind Kind;
        /// <summary>Universal time</summary>
        public double Time;
        /// <summary>The agency of the player. On servers that hide craft only its members read the entry</summary>
        public Guid Agency;
        public string Player = string.Empty;
        /// <summary>Who flew the other vessel of a docking, or empty</summary>
        public string OtherPlayer = string.Empty;
        /// <summary>The vessel, or the kerbal who died</summary>
        public string Subject = string.Empty;
        /// <summary>The vessel that was docked to</summary>
        public string OtherVessel = string.Empty;
        public string Body = string.Empty;
        /// <summary>The step of a record: km for the height, m/s for the speed</summary>
        public int Value;
        /// <summary>Nobody landed on this body before</summary>
        public bool First;

        public string Describe(MissionLogText text, Func<string, string> name = null)
        {
            name = name ?? (n => n);
            return string.Format(Pattern(text), name(Player), name(OtherPlayer), name(Subject), name(OtherVessel), name(Body), Value);
        }

        private string Pattern(MissionLogText text)
        {
            switch (Kind)
            {
                case MissionLogKind.Launch: return text.Launch;
                case MissionLogKind.Docking: return OtherPlayer == string.Empty ? text.Docking : text.DockingTogether;
                case MissionLogKind.Landing: return First ? text.FirstLanding : text.Landing;
                case MissionLogKind.Height: return text.Height;
                case MissionLogKind.Speed: return text.Speed;
                case MissionLogKind.Death: return text.Death;
                default: return string.Empty;
            }
        }
    }

    /// <summary>
    /// The sentences. {0} is the player, {1} the other player, {2} the vessel or kerbal, {3} the other vessel, {4} the body, {5} the number of a record.
    /// </summary>
    public class MissionLogText
    {
        public string Launch { get; set; } = "{0} launched {2}";
        public string Docking { get; set; } = "{0} docked {2} to {3}";
        public string DockingTogether { get; set; } = "{0} and {1} docked {2} to {3}";
        public string Landing { get; set; } = "{0} landed {2} on {4}";
        public string FirstLanding { get; set; } = "{0} landed {2} on {4}, the first landing there";
        public string Height { get; set; } = "Record: {0} is {5} km above {4} with {2}";
        public string Speed { get; set; } = "Record: {0} flies at {5} m/s with {2}";
        public string Death { get; set; } = "{0} lost {2}";
    }
}
