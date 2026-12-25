using Contracts;
using HarmonyLib;
using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.Lock;
using LmpClient.Systems.VesselEvaSys;
using LmpClient.VesselUtilities;
using LmpCommon.Ksc;
using LmpCommon.Locks;
using Strategies;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Upgradeables;

namespace LmpClient.Systems.KscWalk
{
    /// <summary>
    /// Lets our kerbal on foot enter the buildings at the space center. See docs/design/buildings.md.
    /// </summary>
    public class KscBuildingSystem : System<KscBuildingSystem>
    {
        /// <summary>Who is higher or lower stands on the roof or on another floor of the ground.</summary>
        private const float MetersUpOrDown = 4;
        private const float SecondsToStop = 5;
        /// <summary>So that the others get the kerbal standing still and turned to the door. Nothing is sent from the VAB.</summary>
        private const float SecondsAtTheDoor = 0.4f;
        private const string InputLock = "LMP_KscBuilding";
        private const ControlTypes OnFoot = ~(ControlTypes.UI_MAIN | ControlTypes.UI_DIALOGS | ControlTypes.UI_DRAGGING | ControlTypes.GUI);

        private static readonly Dictionary<KscBuilding, string> Facilities = new Dictionary<KscBuilding, string>
        {
            [KscBuilding.VehicleAssembly] = "VehicleAssemblyBuilding",
            [KscBuilding.SpaceplaneHangar] = "SpaceplaneHangar",
            [KscBuilding.TrackingStation] = "TrackingStation",
            [KscBuilding.MissionControl] = "MissionControl",
            [KscBuilding.AstronautComplex] = "AstronautComplex",
            [KscBuilding.Administration] = "Administration",
            [KscBuilding.Research] = "ResearchAndDevelopment"
        };

        /// <summary>The one of the four windows that is open, in the overview or over the flight.</summary>
        private KscBuilding _window;
        private KscBuilding _entering;
        private float _enteringSince;
        private float _atTheDoorSince;
        /// <summary>The kerbal at the door while we are in the VAB, the SPH or the tracking station.</summary>
        private Guid _waitingVessel;
        private string _waitingKerbal;
        /// <summary>KSP forgets it in a flight, but not in the overview.</summary>
        private ConfigNode _unfinishedCraft;
        /// <summary>What was on the drawing board when the player left the editor without launching it.</summary>
        private ConfigNode _leftInEditor;
        private bool _cameOut;
        private int _leftWindowInFrame;

        private static BuildingsText Text => LocalizationContainer.BuildingsText;

        public override string SystemName { get; } = nameof(KscBuildingSystem);

        /// <summary>
        /// The prompt is on the screen, or the kerbal is about to go in.
        /// </summary>
        public bool AsksToEnter { get; private set; }

        /// <summary>
        /// The building that this player is in, whether on foot or from the overview.
        /// </summary>
        public KscBuilding Current
        {
            get
            {
                switch (HighLogic.LoadedScene)
                {
                    case GameScenes.EDITOR:
                        return EditorDriver.editorFacility == EditorFacility.SPH ? KscBuilding.SpaceplaneHangar : KscBuilding.VehicleAssembly;
                    case GameScenes.TRACKSTATION:
                        return KscBuilding.TrackingStation;
                    default:
                        return _window;
                }
            }
        }

        /// <summary>
        /// A craft that was not launched and that the editor will show again, or null. It is in no file.
        /// </summary>
        public ConfigNode UnfinishedCraft => _leftInEditor != null && _leftInEditor == ShipConstruction.ShipConfig && _leftInEditor.HasNode("PART") ? _leftInEditor : null;

        protected override void OnEnabled()
        {
            base.OnEnabled();
            GameEvents.onGUIMissionControlSpawn.Add(EnteredMissionControl);
            GameEvents.onGUIAstronautComplexSpawn.Add(EnteredAstronautComplex);
            GameEvents.onGUIAdministrationFacilitySpawn.Add(EnteredAdministration);
            GameEvents.onGUIRnDComplexSpawn.Add(EnteredResearch);
            GameEvents.onGUIMissionControlDespawn.Add(LeftWindow);
            GameEvents.onGUIAstronautComplexDespawn.Add(LeftWindow);
            GameEvents.onGUIAdministrationFacilityDespawn.Add(LeftWindow);
            GameEvents.onGUIRnDComplexDespawn.Add(LeftWindow);
            GameEvents.onGameSceneLoadRequested.Add(LeavingScene);
            GameEvents.onLevelWasLoadedGUIReady.Add(LevelLoaded);
            GameEvents.onFlightReady.Add(FlightReady);
            SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, WatchTheDoors));
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            LeavingScene(GameScenes.MAINMENU);
            AsksToEnter = false;
            GameEvents.onGUIMissionControlSpawn.Remove(EnteredMissionControl);
            GameEvents.onGUIAstronautComplexSpawn.Remove(EnteredAstronautComplex);
            GameEvents.onGUIAdministrationFacilitySpawn.Remove(EnteredAdministration);
            GameEvents.onGUIRnDComplexSpawn.Remove(EnteredResearch);
            GameEvents.onGUIMissionControlDespawn.Remove(LeftWindow);
            GameEvents.onGUIAstronautComplexDespawn.Remove(LeftWindow);
            GameEvents.onGUIAdministrationFacilityDespawn.Remove(LeftWindow);
            GameEvents.onGUIRnDComplexDespawn.Remove(LeftWindow);
            GameEvents.onGameSceneLoadRequested.Remove(LeavingScene);
            GameEvents.onLevelWasLoadedGUIReady.Remove(LevelLoaded);
            GameEvents.onFlightReady.Remove(FlightReady);
        }

        /// <summary>
        /// The kerbal at the door stays ours while we are in the VAB, the SPH or the tracking station. Without an owner, everybody near it
        /// could take it over, and it could be pushed away.
        /// </summary>
        public bool Keeps(LockDefinition ownLock) => _waitingVessel != Guid.Empty &&
            (ownLock.Type == LockType.Kerbal ? ownLock.KerbalName == _waitingKerbal : ownLock.VesselId == _waitingVessel);

        /// <summary>
        /// Call it when KSP is about to load the overview. Returns false when nobody waits at the door.
        /// </summary>
        public bool TryReturnToKerbal()
        {
            if (_waitingVessel == Guid.Empty || HighLogic.LoadedScene != GameScenes.EDITOR && HighLogic.LoadedScene != GameScenes.TRACKSTATION) return false;

            var index = HighLogic.CurrentGame.flightState.protoVessels.FindIndex(v => v.vesselID == _waitingVessel);
            if (index < 0)
            {
                LunaScreenMsg.PostScreenMessage(Text.NoKerbal, 5, ScreenMessageStyle.UPPER_CENTER);
                return false;
            }

            _unfinishedCraft = ShipConstruction.ShipConfig;
            FlightDriver.StartAndFocusVessel("persistent", index);
            return true;
        }

        private void WatchTheDoors()
        {
            AsksToEnter = _entering != KscBuilding.None;
            if (!HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready) return;

            if (_window != KscBuilding.None)
            {
                if (Input.GetKeyUp(KeyCode.Escape) && !PopupDialog.CheckForOpenDialogs()) KscBuildingScreens.Close(_window);
                return;
            }

            // The same key that closes the window opens KSP's pause menu in this frame.
            if (Time.frameCount == _leftWindowInFrame) return;
            if (_entering == KscBuilding.None) InputLockManager.RemoveControlLock(InputLock);

            var kerbal = VesselCommon.IsSpectating || !FlightGlobals.ActiveVessel || !FlightGlobals.ActiveVessel.isEVA ? null : FlightGlobals.ActiveVessel.evaController;
            if (_entering != KscBuilding.None)
            {
                GoIn(kerbal);
                return;
            }

            if (!kerbal || !CanGoIn(kerbal)) return;

            var isAtDoor = TryFindDoor(kerbal.vessel, out var building, out var way);
            if (_cameOut && isAtDoor) Turn(kerbal, -way);
            _cameOut = false;
            if (!isAtDoor) return;

            var name = Text.NameOf(building);
            if (IsDestroyed(building)) Prompt(string.Format(Text.Destroyed, name));
            else if (!IsOpen(building)) Prompt(string.Format(Text.Closed, name));
            else
            {
                AsksToEnter = true;
                Prompt(string.Format(Text.Enter, name, GameSettings.EVA_Use.name));
                if (!GameSettings.EVA_Use.GetKeyDown()) return;

                _entering = building;
                _enteringSince = Time.realtimeSinceStartup;
                _atTheDoorSince = 0;
                InputLockManager.SetControlLock(OnFoot, InputLock);
            }
        }

        /// <summary>KSP shows its own prompts for a kerbal like this, and only for the moment.</summary>
        private static void Prompt(string text) => ScreenMessages.PostScreenMessage(text, 0.1f, ScreenMessageStyle.KERBAL_EVA);

        /// <summary>At a ladder and while the kerbal builds, KSP uses the same key.</summary>
        private static bool CanGoIn(KerbalEVA kerbal) => kerbal.Ready && kerbal.vessel.Landed && !kerbal.vessel.packed && !kerbal.isRagdoll && !kerbal.OnALadder &&
            !kerbal.InConstructionMode && !kerbal.PartPlacementMode &&
            !MapView.MapIsEnabled && InputLockManager.IsUnlocked(ControlTypes.EVA_INPUT) && KerbalInternals.LaddersInReach(kerbal).Count == 0;

        private void GoIn(KerbalEVA kerbal)
        {
            if (!kerbal || kerbal.isRagdoll || Time.realtimeSinceStartup - _enteringSince > SecondsToStop || !TryFindDoor(kerbal.vessel, out _, out var way))
            {
                StopEntering();
                return;
            }

            if (kerbal.fsm.CurrentState != kerbal.st_idle_gr && kerbal.fsm.CurrentState != kerbal.st_idle_b_gr) return;

            if (_atTheDoorSince <= 0)
            {
                Turn(kerbal, way);
                _atTheDoorSince = Time.realtimeSinceStartup;
            }
            else if (Time.realtimeSinceStartup - _atTheDoorSince > SecondsAtTheDoor)
            {
                var building = _entering;
                _entering = KscBuilding.None;
                switch (building)
                {
                    case KscBuilding.VehicleAssembly:
                        LeaveKerbalAtDoor(kerbal, () => Build(EditorFacility.VAB));
                        break;
                    case KscBuilding.SpaceplaneHangar:
                        LeaveKerbalAtDoor(kerbal, () => Build(EditorFacility.SPH));
                        break;
                    case KscBuilding.TrackingStation:
                        LeaveKerbalAtDoor(kerbal, () => HighLogic.LoadScene(GameScenes.TRACKSTATION));
                        break;
                    default:
                        UIPartActionController.Instance?.Deselect(false);
                        KscBuildingScreens.Open(building);
                        break;
                }
            }
        }

        private void StopEntering()
        {
            _entering = KscBuilding.None;
            InputLockManager.RemoveControlLock(InputLock);
        }

        private static void Turn(KerbalEVA kerbal, Vector3 direction)
        {
            var up = (Vector3)kerbal.vessel.upAxis;
            direction = Vector3.ProjectOnPlane(direction, up);
            if (direction.sqrMagnitude < 0.01f) return;
            KerbalInternals.LetGoOfTheGround(kerbal);
            kerbal.vessel.SetRotation(Quaternion.LookRotation(direction, up));
        }

        /// <summary>
        /// Leaves the flight like the buttons of KSP's pause menu.
        /// </summary>
        private void LeaveKerbalAtDoor(KerbalEVA kerbal, Action loadScene)
        {
            _waitingVessel = kerbal.vessel.id;
            _waitingKerbal = kerbal.vessel.GetVesselCrew().FirstOrDefault()?.name;
            AccessTools.Method(typeof(FlightGlobals), "ClearpersistentIdDictionaries").Invoke(null, null);
            GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            loadScene();
        }

        /// <summary>The craft of the last time is there again, as when the player comes from the overview.</summary>
        private static void Build(EditorFacility facility)
        {
            EditorDriver.StartupBehaviour = ShipConstruction.ShipConfig != null && ShipConstruction.ShipType == facility
                ? EditorDriver.StartupBehaviours.LOAD_FROM_CACHE
                : EditorDriver.StartupBehaviours.START_CLEAN;
            EditorDriver.StartEditor(facility);
        }

        private void ForgetKerbal()
        {
            _waitingVessel = Guid.Empty;
            _waitingKerbal = null;
            _unfinishedCraft = null;
        }

        private static bool TryFindDoor(Vessel vessel, out KscBuilding building, out Vector3 way)
        {
            foreach (var candidate in KscDoors.Buildings)
            {
                var facility = FacilityOf(candidate);
                if (!facility) continue;

                var place = facility.transform.InverseTransformPoint(vessel.transform.position);
                if (Mathf.Abs(place.y) > MetersUpOrDown) continue;

                //An upgrade that came during this walk only shows in the next scene, and so do its doors
                var toDoor = KscDoors.Nearest(candidate, Array.IndexOf(facility.UpgradeLevels, facility.CurrentLevel), place.x, place.z);
                if (toDoor.Meters > KscDoors.Reach) continue;

                building = candidate;
                way = facility.transform.TransformDirection(new Vector3((float)toDoor.X, 0, (float)toDoor.Z));
                return true;
            }

            building = KscBuilding.None;
            way = Vector3.zero;
            return false;
        }

        private static UpgradeableFacility FacilityOf(KscBuilding building)
        {
            var facility = PSystemSetup.Instance.GetSpaceCenterFacility(Facilities[building])?.facilityTransform;
            return facility ? facility.GetComponent<UpgradeableFacility>() : null;
        }

        /// <summary>The limit is the one of KSP.</summary>
        private static bool IsDestroyed(KscBuilding building) =>
            FacilityOf(building).GetComponentsInChildren<DestructibleBuilding>().Where(b => !b.IsIntact).Sum(b => b.FacilityDamageFraction) >= 70;

        private static bool IsOpen(KscBuilding building)
        {
            var allowed = HighLogic.CurrentGame.Parameters.SpaceCenter;
            switch (building)
            {
                case KscBuilding.VehicleAssembly: return allowed.CanGoInVAB;
                case KscBuilding.SpaceplaneHangar: return allowed.CanGoInSPH;
                case KscBuilding.TrackingStation: return allowed.CanGoInTrackingStation;
                case KscBuilding.MissionControl: return allowed.CanGoToMissionControl && ContractSystem.Instance;
                case KscBuilding.AstronautComplex: return allowed.CanGoToAstronautC;
                case KscBuilding.Administration: return allowed.CanGoToAdmin && StrategySystem.Instance;
                case KscBuilding.Research: return allowed.CanGoToRnD && ResearchAndDevelopment.Instance;
                default: return false;
            }
        }

        private void EnteredMissionControl() => _window = KscBuilding.MissionControl;
        private void EnteredAstronautComplex() => _window = KscBuilding.AstronautComplex;
        private void EnteredAdministration() => _window = KscBuilding.Administration;
        private void EnteredResearch() => _window = KscBuilding.Research;

        private void LeftWindow()
        {
            _window = KscBuilding.None;
            if (!HighLogic.LoadedSceneIsFlight) return;

            KscBuildingScreens.Closed();
            _leftWindowInFrame = Time.frameCount;
            _cameOut = true;
        }

        private void LeavingScene(GameScenes next)
        {
            StopEntering();
            if (HighLogic.LoadedSceneIsEditor)
                _leftInEditor = next == GameScenes.FLIGHT && FlightDriver.StartupBehaviour != FlightDriver.StartupBehaviours.RESUME_SAVED_FILE ? null : ShipConstruction.ShipConfig;
            if (HighLogic.LoadedSceneIsFlight) KscBuildingScreens.Close(_window);
            _window = KscBuilding.None;
            _cameOut = false;
            if (next != GameScenes.EDITOR && next != GameScenes.TRACKSTATION && next != GameScenes.FLIGHT) ForgetKerbal();
        }

        private void LevelLoaded(GameScenes scene) // KSP events do not take a static method
        {
            if (scene == GameScenes.SPACECENTER) KscBuildingScreens.Remember();
        }

        /// <summary>
        /// We are back at the door, or left the building with a craft. Then the kerbal stands there without a player.
        /// </summary>
        private void FlightReady()
        {
            if (_waitingVessel == Guid.Empty) return;

            _cameOut = FlightGlobals.ActiveVessel && FlightGlobals.ActiveVessel.id == _waitingVessel;
            if (_cameOut) ShipConstruction.ShipConfig = _unfinishedCraft;
            else LockSystem.Singleton.ReleaseAllVesselLocks(new[] { _waitingKerbal }, _waitingVessel);
            ForgetKerbal();
        }
    }
}
