using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Missions
{
    /// <summary>
    /// Something that happened, and who took part
    /// </summary>
    public struct SeenDeed
    {
        public SeenDeed(Deed deeds, string[] players)
        {
            Deeds = deeds;
            Players = players;
        }

        public Deed Deeds { get; }
        public string[] Players { get; }
    }

    /// <summary>
    /// Finds the deeds in the news of all flights that do not depend on what a kerbal did before. Nothing here is saved.
    /// </summary>
    public class FlightWatch
    {
        public const string Home = "Kerbin";
        public const string Moon = "Mun";
        public const double SpaceBegins = 70000;
        public const double High = 5000;
        public const double VeryHigh = 20000;
        private const double Drives = 5;

        private static readonly TimeSpan AtTheSameTime = TimeSpan.FromSeconds(10);
        private static readonly string[] NoCraft = { "Debris", "Flag", "SpaceObject", "Unknown", "DroppedPart", "DeployedSciencePart", "DeployedScienceController", "DeployedGroundPart" };

        private readonly Dictionary<Guid, string> _situations = new Dictionary<Guid, string>();
        private readonly Dictionary<string, DateTime> _onFoot = new Dictionary<string, DateTime>();
        private readonly Dictionary<string, KeyValuePair<Guid, DateTime>> _inOrbit = new Dictionary<string, KeyValuePair<Guid, DateTime>>();

        public List<SeenDeed> See(FlightNews news, DateTime now)
        {
            var seen = new List<SeenDeed>();
            if (NoCraft.Contains(news.Type)) return seen;

            _situations.TryGetValue(news.Vessel, out var before);
            _situations[news.Vessel] = news.Situation;
            var own = news.IsKerbal ? OfKerbal(news) : OfCraft(news, before);
            if (own != Deed.None) seen.Add(new SeenDeed(own, news.Players));

            if (news.IsKerbal && news.IsAtKerbin && news.Stands)
            {
                _onFoot[news.Pilot] = now;
                Together(Deed.BothOnFoot, _onFoot.Where(p => now - p.Value < AtTheSameTime).Select(p => p.Key));
            }

            if (!news.IsKerbal && news.IsAtKerbin && news.Situation == "ORBITING" && news.Crew.Count > 0)
            {
                _inOrbit[news.Pilot] = new KeyValuePair<Guid, DateTime>(news.Vessel, now);
                Together(Deed.TwoShips, _inOrbit.Where(p => now - p.Value.Value < AtTheSameTime).GroupBy(p => p.Value.Key).Select(ship => ship.First().Key));
            }

            return seen;

            void Together(Deed deed, IEnumerable<string> players)
            {
                var all = players.OrderBy(p => p).ToArray();
                if (all.Length > 1) seen.Add(new SeenDeed(deed, all));
            }
        }

        public void Forget(Guid vessel) => _situations.Remove(vessel);

        /// <summary>
        /// A kerbal who jumps on the Mun is on a suborbital flight for KSP, but that is no walk in space.
        /// </summary>
        private static Deed OfKerbal(FlightNews news) =>
            news.IsInSpace && (news.IsAtKerbin || news.Situation != "SUB_ORBITAL") ? Deed.GoOutside : news.Body == Moon && news.Situation == "LANDED" ? Deed.WalkOnMun : Deed.None;

        private static Deed OfCraft(FlightNews news, string before)
        {
            var deeds = Deed.None;
            var together = news.Players.Length > 1;
            void Did(Deed deed, bool really)
            {
                if (really) deeds |= deed;
            }

            var inOrbit = news.Situation == "ORBITING";
            Did(Deed.StationInOrbit, inOrbit && news.Type == "Station");
            if (news.Crew.Count == 0) return deeds;

            Did(Deed.LaunchTogether, together && before == "PRELAUNCH" && news.Situation != "PRELAUNCH");
            Did(Deed.DriveTogether, together && news.Type == "Rover" && news.IsAtKerbin && news.Situation == "LANDED" && news.Speed > Drives);
            Did(Deed.High, !news.Stands && (news.Height >= High || !news.IsAtKerbin));
            Did(Deed.VeryHigh, !news.Stands && (news.Height >= VeryHigh || !news.IsAtKerbin));
            Did(Deed.SpaceTogether, together && news.IsInSpace);
            Did(Deed.OrbitTogether, together && inOrbit && news.IsAtKerbin);
            Did(Deed.StationTogether, together && inOrbit && news.Type == "Station");
            Did(Deed.MunTogether, together && news.Body == Moon);
            Did(Deed.OrbitMun, inOrbit && news.Body == Moon);
            Did(Deed.LandOnMunTogether, together && news.Body == Moon && news.Situation == "LANDED");
            return deeds;
        }
    }
}
