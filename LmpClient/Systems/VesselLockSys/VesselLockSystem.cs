using LmpClient.Base;
using LmpClient.Events;
using LmpClient.Localization;
using LmpClient.Systems.Aboard;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.VesselUtilities;
using LmpCommon.Aboard;
using LmpCommon.Locks;
using System;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.VesselLockSys
{
    /// <summary>
    /// This class handles the locks in the vessel
    /// </summary>
    public class VesselLockSystem : System<VesselLockSystem>
    {
        #region Fields & properties

        public const string SpectateLock = "LMP_Spectating";
        public const ControlTypes BlockAllControls = (ControlTypes.ALLBUTCAMERAS ^ ControlTypes.MAP ^ ControlTypes.PAUSE ^
                                                      ControlTypes.APPLAUNCHER_BUTTONS ^ ControlTypes.VESSEL_SWITCHING ^ ControlTypes.GUI) |
                                                     ControlTypes.MANNODE_ADDEDIT | ControlTypes.MANNODE_DELETE;

        /// <summary>
        /// A claw joins our vessel and another one at this moment. We keep the locks of our vessel until that is done
        /// </summary>
        public bool IsGrabbing { get; set; }

        private const float SecondsToRead = 8;

        private ScreenMessage _spectateMessage;
        private string _pilot, _toldPilot;
        private float _pilotSince;

        private string GetVesselOwner => VesselCommon.IsSpectating ?
            LockSystem.LockQuery.GetControlLockOwner(FlightGlobals.ActiveVessel.id) :
            "";

        private VesselLockEvents VesselLockEvents { get; } = new VesselLockEvents();

        /// <summary>Keys that a player presses who wants to fly</summary>
        private static KeyBinding[] FlightKeys => new[]
        {
            GameSettings.PITCH_DOWN, GameSettings.PITCH_UP, GameSettings.YAW_LEFT, GameSettings.YAW_RIGHT, GameSettings.ROLL_LEFT, GameSettings.ROLL_RIGHT,
            GameSettings.THROTTLE_UP, GameSettings.SAS_TOGGLE
        };

        /// <summary>In the cabin the same keys can walk with FreeIva</summary>
        private static bool TriesToFly => CameraManager.Instance != null && CameraManager.Instance.currentCameraMode == CameraManager.CameraMode.Flight &&
                                          !TextInput.IsTypingAnywhere && (FlightKeys.Any(key => key.GetKeyDown(true)) ||
                                          // The engineer may do that.
                                          GameSettings.LAUNCH_STAGES.GetKeyDown(true) && !AboardSystem.Singleton.Roles.IsOwn(AboardRole.Engineer));

        #endregion

        #region Base overrides

        public override string SystemName { get; } = nameof(VesselLockSystem);

        protected override void OnEnabled()
        {
            base.OnEnabled();
            GameEvents.onVesselChange.Add(VesselLockEvents.OnVesselChange);
            GameEvents.onLevelWasLoadedGUIReady.Add(VesselLockEvents.LevelLoaded);
            GameEvents.onVesselLoaded.Add(VesselLockEvents.VesselLoaded);
            LockEvent.onLockAcquire.Add(VesselLockEvents.LockAcquire);
            LockEvent.onLockRelease.Add(VesselLockEvents.LockReleased);
            VesselUnloadEvent.onVesselUnloading.Add(VesselLockEvents.VesselUnloading);
            FlightDriverEvent.onFlightStarted.Add(VesselLockEvents.FlightStarted);

            SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, UpdateOnScreenSpectateMessage));
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            GameEvents.onVesselChange.Remove(VesselLockEvents.OnVesselChange);
            GameEvents.onLevelWasLoadedGUIReady.Remove(VesselLockEvents.LevelLoaded);
            GameEvents.onVesselLoaded.Remove(VesselLockEvents.VesselLoaded);
            LockEvent.onLockAcquire.Remove(VesselLockEvents.LockAcquire);
            LockEvent.onLockRelease.Remove(VesselLockEvents.LockReleased);
            VesselUnloadEvent.onVesselUnloading.Remove(VesselLockEvents.VesselUnloading);
            FlightDriverEvent.onFlightStarted.Remove(VesselLockEvents.FlightStarted);
        }

        #endregion

        #region Update methods

        /// <summary>
        /// Tells who flies when that is new, and when this player tries to
        /// </summary>
        private void UpdateOnScreenSpectateMessage()
        {
            var pilot = VesselCommon.IsSpectating && HighLogic.LoadedSceneIsFlight && FlightGlobals.ActiveVessel ? GetVesselOwner : null;
            if (string.IsNullOrEmpty(pilot))
            {
                if (_spectateMessage != null) _spectateMessage.duration = 0f;
                _spectateMessage = null;
                _pilot = _toldPilot = null;
                return;
            }

            if (pilot != _pilot) _pilotSince = Time.unscaledTime;
            _pilot = pilot;
            // After coming aboard it takes a moment until the game knows who sits where.
            if (Time.unscaledTime < _pilotSince + 2 || pilot == _toldPilot && !TriesToFly) return;
            if (_spectateMessage != null) _spectateMessage.duration = 0f;
            var text = LocalizationContainer.AboardText;
            _spectateMessage = LunaScreenMsg.PostScreenMessage(string.Format(AboardSystem.Singleton.Others.ContainsKey(pilot) ? text.PilotFliesAsk : text.PilotFlies, pilot),
                SecondsToRead, ScreenMessageStyle.UPPER_CENTER);
            _toldPilot = pilot;
        }

        #endregion

        #region Public methods

        public void FinishGrabbing()
        {
            IsGrabbing = false;
            VesselLockEvents.OnVesselChange(FlightGlobals.ActiveVessel);
        }

        /// <summary>
        /// While the server has not confirmed a docking we cannot release locks. Call it when the player left the flight in the meantime
        /// </summary>
        public void ReleaseLocksOfLeftFlight() => VesselLockEvents.LevelLoaded(HighLogic.LoadedScene);

        public void StartSpectating(Guid spectatingVesselId)
        {
            VesselCommon.IsSpectating = true;

            //Lock all vessel controls
            InputLockManager.SetControlLock(BlockAllControls, SpectateLock);

            LockSystem.Singleton.AcquireSpectatorLock();
            LockSystem.Singleton.ReleaseAllPlayerSpecifiedLocks(LockType.Control, LockType.Update, LockType.Kerbal, LockType.UnloadedUpdate);

            SpectateEvent.onStartSpectating.Fire();
        }

        public void StopSpectating()
        {
            if (HighLogic.LoadedSceneIsFlight && FlightGlobals.ActiveVessel && !LmpClient.Systems.Agency.VesselOwnershipClient.HasConfirmedControl(FlightGlobals.ActiveVessel.id)) return;
            VesselCommon.IsSpectating = false;

            //Unlock all vessel controls
            InputLockManager.RemoveControlLock(SpectateLock);

            if (LockSystem.LockQuery.SpectatorLockExists(SettingsSystem.CurrentSettings.PlayerName))
                LockSystem.Singleton.ReleaseSpectatorLock();

            //We are not spectating anymore so try to get as many unloaded update locks as possible
            foreach (var vessel in FlightGlobals.Vessels)
            {
                if (!LockSystem.LockQuery.UnloadedUpdateLockExists(vessel.id))
                    LockSystem.Singleton.AcquireUnloadedUpdateLock(vessel.id);
            }

            if (PauseMenu.exists && PauseMenu.isOpen)
                PauseMenu.canSaveAndExit = FlightGlobals.ClearToSave();

            SpectateEvent.onFinishedSpectating.Fire();
        }

        #endregion
    }
}
