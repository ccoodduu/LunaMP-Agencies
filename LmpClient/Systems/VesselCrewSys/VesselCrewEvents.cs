using LmpClient.Base;
using LmpClient.Systems.Aboard;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.Systems.VesselRemoveSys;
using LmpClient.Utilities;
using System;

namespace LmpClient.Systems.VesselCrewSys
{
    public class VesselCrewEvents : SubSystem<VesselCrewSystem>
    {
        /// <summary>
        /// A kerbal that is not ready outside yet, and the vessel that it left
        /// </summary>
        private KerbalEVA _goesOut;
        private Guid _left;

        /// <summary>
        /// Event triggered when a kerbal boards a vessel
        /// </summary>
        public void OnCrewBoard(Guid kerbalId, string kerbalName, Part part)
        {
            if (LmpClient.Systems.Agency.ToolingClient.IsBoarding(kerbalId)) return;
            LunaLog.Log("Crew boarding detected!");

            var vesselId = part.vessel.id;
            VesselRemoveSystem.Singleton.KillVessel(kerbalId, true, "Killing kerbal-vessel as it boarded a vessel");
            AboardSystem.Singleton.WhenInside(vesselId, () =>
            {
                // The part can have docked, or left with another vessel, since then.
                var boarded = part ? part.vessel : FlightGlobals.FindVessel(vesselId) ?? FlightGlobals.ActiveVessel;
                VesselRemoveSystem.Singleton.MessageSender.SendVesselRemove(kerbalId, true, "Kerbal boarded vessel", boarded?.id ?? vesselId);
                LockSystem.Singleton.ReleaseAllVesselLocks(new[] { kerbalName }, kerbalId);
                VesselProtoSystem.Singleton.MessageSender.SendVesselMessage(boarded, false, "Crew boarded");
            });
        }

        /// <summary>
        /// Trigger an event once the kerbal in EVA is ready to be sent
        /// </summary>
        public void OnCrewEva(GameEvents.FromToAction<Part, Part> data)
        {
            LmpClient.Systems.Agency.ToolingClient.BindEva(data);
            _goesOut = data.to.FindModuleImplementing<KerbalEVA>();
            _left = data.from != null ? data.from.vessel.id : Guid.Empty;
            EvaReady.FireOnCrewEvaReady(_goesOut);
        }

        /// <summary>
        /// Kerbal in eva is initialized with orbit data and ready to be sent to the server
        /// </summary>
        public void CrewEvaReady(Vessel evaVessel)
        {
            VesselProtoSystem.Singleton.MessageSender.SendVesselAtOnce(evaVessel, "Kerbal EVA");
            _goesOut = null;
        }

        /// <summary>
        /// Crew in the vessel has been modified so send the vessel to the server. The others only move the kerbals.
        /// </summary>
        public void OnCrewModified(Vessel vessel)
        {
            if (_goesOut != null && vessel.id == _left)
            {
                // The others hear first that the kerbal is outside. It would be nowhere in between.
                CoroutineUtil.StartConditionRoutine("CrewLeft", () => { if (vessel) OnCrewModified(vessel); }, () => _goesOut == null, float.MaxValue);
                return;
            }

            if (!vessel.isEVA && LockSystem.LockQuery.UnloadedUpdateLockBelongsToPlayer(vessel.id, SettingsSystem.CurrentSettings.PlayerName))
                VesselProtoSystem.Singleton.MessageSender.SendVesselMessage(vessel, false, "Crew modified");
        }
    }
}
