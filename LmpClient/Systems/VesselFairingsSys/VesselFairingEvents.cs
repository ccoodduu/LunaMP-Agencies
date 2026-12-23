using LmpClient.Base;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;

namespace LmpClient.Systems.VesselFairingsSys
{
    public class VesselFairingEvents : SubSystem<VesselFairingsSystem>
    {
        public void FairingsDeployed(Part part)
        {
            //The game of a player who only watches opens the fairing too
            if (LockSystem.LockQuery.UpdateLockExists(part.vessel.id) &&
                !LockSystem.LockQuery.UpdateLockBelongsToPlayer(part.vessel.id, SettingsSystem.CurrentSettings.PlayerName))
                return;

            LunaLog.Log($"Detected fairings deployed! Part: {part.partName}");
            System.MessageSender.SendVesselFairingDeployed(part.vessel, part.flightID);
        }
    }
}
