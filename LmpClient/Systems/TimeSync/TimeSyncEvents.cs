using LmpClient.Base;
using LmpClient.Systems.VesselPositionSys;

namespace LmpClient.Systems.TimeSync
{
    public class TimeSyncEvents : SubSystem<TimeSyncSystem>
    {
        /// <summary>
        /// When we start to watch the vessel of another player, force a sync with the server. When our own ship became a part of another one we
        /// also watch until we hear of the docking. Nobody else moves that ship, so at the speed of an orbit a jump of the clock would put
        /// the other ship meters away for every millisecond, or into ours. There the usual slow correction is enough.
        /// </summary>
        public void OnStartSpectating()
        {
            var vessel = FlightGlobals.ActiveVessel;
            if (!vessel || VesselPositionSystem.CurrentVesselUpdate.ContainsKey(vessel.id)) System.ForceTimeSync();
        }
    }
}
