using System.Linq;

namespace LmpCommon.Missions
{
    /// <summary>
    /// The names are in the saved file, so they stay.
    /// </summary>
    public enum MissionId : byte { Walk, Hop, Space, Orbit, SpaceWalk, Docking, Station, Mun, MunLanding }

    public class MissionStep
    {
        public MissionStep(Deed deed, Deed after = Deed.None)
        {
            Deed = deed;
            After = after;
        }

        public Deed Deed { get; }

        /// <summary>
        /// What a kerbal has to have done in this flight before it comes home
        /// </summary>
        public Deed After { get; }

        /// <summary>
        /// Not in a sandbox. Such a step is the last one of its mission, so that the others keep their numbers.
        /// </summary>
        public bool OnlyWithScience => Deed == Deed.FirstScience;
    }

    /// <summary>
    /// A mission to begin with, for two players. See docs/design/first-missions.md
    /// </summary>
    public class FirstMission
    {
        public static readonly FirstMission[] All =
        {
            new FirstMission(MissionId.Walk, null, new MissionStep(Deed.BothOnFoot), new MissionStep(Deed.DriveTogether), new MissionStep(Deed.FirstScience)),
            new FirstMission(MissionId.Hop, "Grasshopper", new MissionStep(Deed.LaunchTogether), new MissionStep(Deed.High), Home(Deed.High)),
            new FirstMission(MissionId.Space, "Skylark", new MissionStep(Deed.VeryHigh), new MissionStep(Deed.SpaceTogether), Home(Deed.SpaceTogether)),
            new FirstMission(MissionId.Orbit, "Swift", new MissionStep(Deed.OrbitTogether), Home(Deed.OrbitTogether)),
            new FirstMission(MissionId.SpaceWalk, "Swift", new MissionStep(Deed.GoOutside), new MissionStep(Deed.GetIn), Home(Deed.GetIn)),
            new FirstMission(MissionId.Docking, "Gannet", new MissionStep(Deed.TwoShips), new MissionStep(Deed.Dock), new MissionStep(Deed.ChangeShip), Home(Deed.Dock)),
            new FirstMission(MissionId.Station, "Nest", new MissionStep(Deed.StationInOrbit), new MissionStep(Deed.DockToStation), new MissionStep(Deed.StationTogether),
                Home(Deed.StationTogether)),
            new FirstMission(MissionId.Mun, "Stork", new MissionStep(Deed.MunTogether), new MissionStep(Deed.OrbitMun), Home(Deed.MunTogether)),
            new FirstMission(MissionId.MunLanding, "Crane", new MissionStep(Deed.LandOnMunTogether), new MissionStep(Deed.WalkOnMun), new MissionStep(Deed.FlagOnMun),
                Home(Deed.LandOnMunTogether)),
        };

        private FirstMission(MissionId id, string readyShip, params MissionStep[] steps)
        {
            Id = id;
            ReadyShip = readyShip;
            Steps = steps;
        }

        public MissionId Id { get; }

        /// <summary>
        /// The craft that we made for it, or null
        /// </summary>
        public string ReadyShip { get; }

        public MissionStep[] Steps { get; }

        public int StepsIn(bool withScience) => Steps.Count(s => withScience || !s.OnlyWithScience);

        public static FirstMission Of(MissionId id) => All.FirstOrDefault(m => m.Id == id);

        private static MissionStep Home(Deed after) => new MissionStep(Deed.ComeHome, after);
    }
}
