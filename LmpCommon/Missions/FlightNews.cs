using System;
using System.Collections.Generic;

namespace LmpCommon.Missions
{
    /// <summary>
    /// What the server hears of a vessel, every second or two while somebody flies it.
    /// </summary>
    public class FlightNews
    {
        public Guid Vessel;
        /// <summary>The names that KSP uses for the types and situations</summary>
        public string Type = string.Empty;
        public string Situation = string.Empty;
        public string Body = string.Empty;
        /// <summary>In meters, the highest since the last news</summary>
        public double Height;
        /// <summary>In m/s over the ground</summary>
        public double Speed;
        /// <summary>The kerbals, and the launch from which the part around each comes</summary>
        public Dictionary<string, uint> Crew = new Dictionary<string, uint>();
        public string Pilot = string.Empty;
        /// <summary>Everybody aboard, with the pilot</summary>
        public string[] Players = new string[0];

        public bool IsKerbal => Type == "EVA";
        public bool IsAtKerbin => Body == FlightWatch.Home;
        public bool Stands => Situation == "LANDED" || Situation == "SPLASHED";
        public bool IsInSpace => !Stands && Situation != "PRELAUNCH" && (!IsAtKerbin || Height >= FlightWatch.SpaceBegins);
    }
}
