using System;
using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.VesselUtilities;

namespace LmpClient.Systems.KerbalSys
{
    public class KerbalEvents : SubSystem<KerbalSystem>
    {
        /// <summary>
        /// Use this event to send the kerbals just when we are about to start a flight.
        /// We use this event instead of onFlightReady as the latter is triggered once UI and everything is ready and this one is triggered
        /// SwitchSceneRequested is triggered before onFlightReady but this event is even earlier in the chain
        /// </summary>
        public void ValidationBeforeAssembly(bool validationResult)
        {
            var crew = FlightDriver.newShipManifest;
            if (crew == null) return;

            foreach (var protoCrew in crew.GetAllCrew(false))
            {
                if (protoCrew == null) continue;

                if (validationResult)
                {
                    //Always set the kerbals in a vessel as assigned
                    System.SetKerbalStatusWithoutTriggeringEvent(protoCrew, ProtoCrewMember.RosterStatus.Assigned);
                    System.MessageSender.SendKerbal(protoCrew);
                    LockSystem.Singleton.AcquireKerbalLock(protoCrew.name, true);
                }
                else if (!LaunchCrew.IsTaken(protoCrew))
                {
                    System.SetKerbalStatusWithoutTriggeringEvent(protoCrew, ProtoCrewMember.RosterStatus.Available);
                    System.MessageSender.SendKerbal(protoCrew);
                    LockSystem.Singleton.ReleaseKerbalLock(protoCrew.name, 0);
                }
            }
        }
        
        /// <summary>
        /// Event triggered after any kerbal status changed (kerbal dies, etc). KSP would overwrite what we set before the change
        /// </summary>
        public void StatusChange(ProtoCrewMember kerbal, ProtoCrewMember.RosterStatus previousStatus, ProtoCrewMember.RosterStatus newStatus)
        {
            if (previousStatus != newStatus)
            {
                //This is the case when we are removing a vessel from another player. This status change event will be called
                if (LockSystem.LockQuery.KerbalLockExists(kerbal.name) && !LockSystem.LockQuery.KerbalLockBelongsToPlayer(kerbal.name, SettingsSystem.CurrentSettings.PlayerName))
                {
                    System.SetKerbalStatusWithoutTriggeringEvent(kerbal, previousStatus);
                    return;
                }

                System.SetKerbalStatusWithoutTriggeringEvent(kerbal, newStatus);
                System.MessageSender.SendKerbal(kerbal);
                System.RefreshCrewDialog();
                //A lost kerbal can come back, and then everybody may launch with it
                if (newStatus == ProtoCrewMember.RosterStatus.Dead || newStatus == ProtoCrewMember.RosterStatus.Missing)
                    LockSystem.Singleton.ReleaseKerbalLock(kerbal.name, 1);
            }
        }

        /// <summary>
        /// This event is triggered when we hire a kerbal (previous type was applicant, new is crew)
        /// Also triggered when we sack a kerbal (previous type was crew, new is applicant)
        /// </summary>
        public void TypeChange(ProtoCrewMember kerbal, ProtoCrewMember.KerbalType previousType, ProtoCrewMember.KerbalType newType)
        {
            if (previousType != newType)
            {
                if (LockSystem.LockQuery.KerbalLockExists(kerbal.name) && !LockSystem.LockQuery.KerbalLockBelongsToPlayer(kerbal.name, SettingsSystem.CurrentSettings.PlayerName))
                {
                    LunaScreenMsg.PostScreenMessage(LocalizationContainer.ScreenText.KerbalNotYours, 5f, ScreenMessageStyle.UPPER_CENTER);
                    System.SetKerbalTypeWithoutTriggeringEvent(kerbal, ProtoCrewMember.KerbalType.Crew);
                    return;
                }

                System.SetKerbalTypeWithoutTriggeringEvent(kerbal, newType);
                System.MessageSender.SendKerbal(kerbal);
                System.RefreshCrewDialog();
            }
        }

        /// <summary>
        /// This event is triggered when a kerbal level changes. We send the new kerbal definition to the server
        /// </summary>
        public void KerbalLevelUp(ProtoCrewMember kerbal)
        {
            //This is the case when we are spectating and the kerbal levels up. Ignore the event and let the controller send the update
            if (LockSystem.LockQuery.KerbalLockExists(kerbal.name) && !LockSystem.LockQuery.KerbalLockBelongsToPlayer(kerbal.name, SettingsSystem.CurrentSettings.PlayerName))
            {
                return;
            }

            System.MessageSender.SendKerbal(kerbal);
            System.RefreshCrewDialog();
        }

        /// <summary>
        /// Force setting the kerbals as missing in a terminated vessel. We are sure that we have the locks as this event is triggered by LMP
        /// </summary>
        public void OnVesselTerminated(ProtoVessel terminatedVessel)
        {
            if (terminatedVessel == null) return;

            //Force setting the kerbals as missing as we don't have their kerbal lock
            var kerbals = terminatedVessel.GetVesselCrew();
            foreach (var kerbal in kerbals)
            {
                KerbalSystem.Singleton.SetKerbalStatusWithoutTriggeringEvent(kerbal, ProtoCrewMember.RosterStatus.Missing);
                System.MessageSender.SendKerbal(kerbal);
                LockSystem.Singleton.ReleaseKerbalLock(kerbal.name, 1);
            }
        }

        /// <summary>
        /// Force setting the kerbals as available in a recovered vessel. We are sure that we have the locks as this event is triggered by LMP
        /// </summary>
        public void OnVesselRecovered(ProtoVessel recoveredVessel)
        {
            if (recoveredVessel == null) return;

            //Force setting the kerbals as missing as we don't have their kerbal lock
            var kerbals = recoveredVessel.GetVesselCrew();
            foreach (var kerbal in kerbals)
            {
                KerbalSystem.Singleton.SetKerbalStatusWithoutTriggeringEvent(kerbal, ProtoCrewMember.RosterStatus.Available);
                System.MessageSender.SendKerbal(kerbal);
                LockSystem.Singleton.ReleaseKerbalLock(kerbal.name, 1);
            }
        }

        /// <summary>
        /// Event triggered by LMP when the vessel will be destroyed. The player who updates the vessel tells what happened to the crew. When this
        /// game does not know that player yet, another one can have the lock of a kerbal, and then it is that one's news
        /// </summary>
        public void OnVesselWillDestroy(Vessel dyingVessel)
        {
            if (dyingVessel == null) return;

            var me = SettingsSystem.CurrentSettings.PlayerName;
            var isOurs = LockSystem.LockQuery.UnloadedUpdateLockBelongsToPlayer(dyingVessel.id, me) || LockSystem.LockQuery.UpdateLockBelongsToPlayer(dyingVessel.id, me);
            foreach (var kerbal in dyingVessel.GetVesselCrew())
            {
                if (!isOurs && LockSystem.LockQuery.KerbalLockExists(kerbal.name) && !LockSystem.LockQuery.KerbalLockBelongsToPlayer(kerbal.name, me)) continue;

                //KSP kills the crew of a vessel that is not loaded, but ProtoCrewMember_Die forbids it, as nobody has the lock of that crew
                if (!dyingVessel.loaded && kerbal.rosterStatus == ProtoCrewMember.RosterStatus.Assigned)
                    System.SetKerbalStatusWithoutTriggeringEvent(kerbal, ProtoCrewMember.RosterStatus.Dead);

                System.MessageSender.SendKerbal(kerbal);
                LockSystem.Singleton.ReleaseKerbalLock(kerbal.name, 0.5f);
            }
        }

        /// <summary>
        /// Whenever we load a vessel trigger a refresh of the astronaut complex if we are in it
        /// </summary>
        public void OnVesselLoaded(Vessel data)
        {
            if (System.AstronautComplex != null)
            {
                System.RefreshCrewDialog();
            }

            // Defer the ValidateAssignments call so bulk vessel loads (e.g. scene transition with
            // many server vessels) coalesce into a single Updated() rather than one per vessel.
            System.RequestGameUpdate();
        }
    }
}
