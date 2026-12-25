using LmpCommon.Ksc;

namespace LmpClient.Localization.Structures
{
    /// <summary>
    /// {0} is the name of the building, {1} the key.
    /// </summary>
    public class BuildingsText
    {
        public string Enter { get; set; } = "[{1}]: Enter {0}";
        public string Inside { get; set; } = "In {0}";
        public string Destroyed { get; set; } = "No entry: {0} is destroyed. It can be repaired in the overview of the space center.";
        public string Closed { get; set; } = "No entry: {0} is closed in this kind of game.";
        public string NoKerbal { get; set; } = "Your kerbal is no longer at the door.";
        public string VehicleAssembly { get; set; } = "the VAB";
        public string SpaceplaneHangar { get; set; } = "the Spaceplane Hangar";
        public string TrackingStation { get; set; } = "the Tracking Station";
        public string MissionControl { get; set; } = "Mission Control";
        public string AstronautComplex { get; set; } = "the Astronaut Complex";
        public string Administration { get; set; } = "the Administration Building";
        public string Research { get; set; } = "Research and Development";
        public string LaunchPad { get; set; } = "the Launch Pad";
        public string Runway { get; set; } = "the Runway";
        public string LaunchHere { get; set; } = "{1} is launching from {0}. It can only be changed when the craft is gone.";

        public string In(KscBuilding building) => string.Format(Inside, NameOf(building));

        public string NameOf(KscBuilding building)
        {
            switch (building)
            {
                case KscBuilding.VehicleAssembly: return VehicleAssembly;
                case KscBuilding.SpaceplaneHangar: return SpaceplaneHangar;
                case KscBuilding.TrackingStation: return TrackingStation;
                case KscBuilding.MissionControl: return MissionControl;
                case KscBuilding.AstronautComplex: return AstronautComplex;
                case KscBuilding.Administration: return Administration;
                case KscBuilding.Research: return Research;
                case KscBuilding.LaunchPad: return LaunchPad;
                case KscBuilding.Runway: return Runway;
                default: return "";
            }
        }
    }
}
