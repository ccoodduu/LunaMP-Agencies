using LmpClient.Base;

namespace LmpClient.Systems.TimeSync
{
    public class TimeSyncEvents : SubSystem<TimeSyncSystem>
    {
        /// <summary>
        /// A vessel split, docked or lost a part
        /// </summary>
        public void OnVesselWasModified(Vessel vessel) => System.StepsBeforeJump = TimeSyncSystem.StepsAfterSplit;
    }
}
