using LmpClient.Base;
using LmpClient.Systems.Aboard;
using LmpClient.Systems.Agency;
using LmpClient.Systems.Lock;
using LmpClient.Systems.PlayerColorSys;
using LmpClient.Systems.SettingsSys;
using LmpClient.Utilities;
using LmpClient.VesselUtilities;
using LmpCommon.Maneuvers;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpClient.Systems.VesselFlightPlanSys
{
    /// <summary>
    /// Tells the others which maneuvers this player plans, and shows theirs on the map. See docs/design/maneuvers.md
    /// </summary>
    public class VesselFlightPlanSystem : MessageSystem<VesselFlightPlanSystem, VesselFlightPlanMessageSender, VesselFlightPlanMessageHandler>
    {
        private const int IntervalInMs = 500;

        private readonly Dictionary<Guid, PlannedManeuver[]> _sent = new Dictionary<Guid, PlannedManeuver[]>();
        private readonly Dictionary<Guid, PlannedManeuver[]> _received = new Dictionary<Guid, PlannedManeuver[]>();
        private readonly Dictionary<Guid, PlanOnMap> _onMap = new Dictionary<Guid, PlanOnMap>();
        private PatchedConicSolver _solver;
        private bool _sceneEnds;

        /// <summary>
        /// The plans of others that are drawn on the map, by vessel
        /// </summary>
        public IReadOnlyDictionary<Guid, PlanOnMap> OnMap => _onMap;

        private static string Me => SettingsSystem.CurrentSettings.PlayerName;

        public override string SystemName { get; } = nameof(VesselFlightPlanSystem);

        protected override void OnEnabled()
        {
            base.OnEnabled();
            SetupRoutine(new RoutineDefinition(IntervalInMs, RoutineExecution.Update, SendOwnPlans));
            SetupRoutine(new RoutineDefinition(IntervalInMs, RoutineExecution.Update, CorrectPlansOfOthers));
            SetupRoutine(new RoutineDefinition(IntervalInMs, RoutineExecution.Update, ChoosePlansOnMap));
            SetupRoutine(new RoutineDefinition(0, RoutineExecution.LateUpdate, DrawPlansOnMap));
            GameEvents.onGameSceneLoadRequested.Add(SceneEnds);
            GameEvents.onLevelWasLoaded.Add(SceneStarts);
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            GameEvents.onGameSceneLoadRequested.Remove(SceneEnds);
            GameEvents.onLevelWasLoaded.Remove(SceneStarts);
            ClearMap();
            _sent.Clear();
            _received.Clear();
            _solver = null;
        }

        /// <summary>
        /// The next maneuver of a vessel, or null
        /// </summary>
        public static PlannedManeuver? Next(Vessel vessel) => VesselPlan.TryRead(vessel, out var plan) && plan.Length > 0 ? plan[0] : (PlannedManeuver?)null;

        public void RemoveVessel(Guid vesselId)
        {
            _sent.Remove(vesselId);
            _received.Remove(vesselId);
        }

        internal void Received(Guid vesselId, PlannedManeuver[] plan)
        {
            // The plan of the one who planned until now can come after the news that this player does it.
            var takesOver = !_sent.ContainsKey(vesselId);
            _received[vesselId] = plan;
            _sent.Remove(vesselId);
            Correct(vesselId, takesOver);
        }

        /// <summary>
        /// KSP removes the nodes when a scene ends, and that is not the pilot's decision.
        /// </summary>
        private void SceneEnds(GameScenes next)
        {
            _sceneEnds = true;
            ClearMap();
        }

        private void SceneStarts(GameScenes scene) => _sceneEnds = false;

        /// <summary>
        /// Also call it before somebody else gets to plan. That player would go on with an old plan.
        /// </summary>
        public void SendOwnPlans()
        {
            if (_sceneEnds || !HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready || !FlightGlobals.ActiveVessel) return;

            var active = FlightGlobals.ActiveVessel;
            if (_solver != active.patchedConicSolver)
            {
                _solver = active.patchedConicSolver;
                _sent.Remove(active.id);
            }

            if (RoleControls.IsPlanner(active.id)) SendIfChanged(active);
            if (VesselCommon.IsSpectating) return;
            foreach (var left in VesselCommon.GetSecondaryVessels().Where(v => _sent.ContainsKey(v.id)).ToList()) SendIfChanged(left);
        }

        private void SendIfChanged(Vessel vessel)
        {
            if (!VesselPlan.TryRead(vessel, out var plan) || _sent.TryGetValue(vessel.id, out var sent) && PlannedManeuver.AreSame(sent, plan)) return;

            MessageSender.SendPlan(vessel.id, plan);
            _sent[vessel.id] = plan;
            _received.Remove(vessel.id);
        }

        private void CorrectPlansOfOthers()
        {
            foreach (var vesselId in _received.Keys.ToList()) Correct(vesselId);
        }

        private void Correct(Guid vesselId, bool takesOver = false)
        {
            if (_sceneEnds || HighLogic.LoadedScene < GameScenes.SPACECENTER || RoleControls.IsPlanner(vesselId) && !takesOver) return;

            var vessel = FlightGlobals.FindVessel(vesselId);
            if (vessel) VesselPlan.Set(vessel, _received[vesselId]);
        }

        private void ChoosePlansOnMap()
        {
            if (_sceneEnds || !MapScreen.IsOpen)
            {
                ClearMap();
                return;
            }

            var gone = new HashSet<Guid>(_onMap.Keys);
            foreach (var control in LockSystem.LockQuery.GetAllControlLocks().Where(l => l.PlayerName != Me).ToList())
            {
                var vessel = FlightGlobals.FindVessel(control.VesselId);
                if (!IsOnMap(vessel) || !VesselPlan.TryRead(vessel, out var plan) || plan.Length == 0) continue;

                if (!_onMap.TryGetValue(vessel.id, out var drawn) || drawn.Vessel != vessel)
                {
                    drawn?.Destroy();
                    _onMap[vessel.id] = drawn = new PlanOnMap(vessel);
                }
                drawn.Update(plan, control.PlayerName, PlayerColorSystem.Singleton.GetPlayerColor(control.PlayerName));
                gone.Remove(vessel.id);
            }

            foreach (var vesselId in gone)
            {
                _onMap[vesselId].Destroy();
                _onMap.Remove(vesselId);
            }
        }

        /// <summary>
        /// KSP itself draws the plan of a vessel with a solver.
        /// </summary>
        private static bool IsOnMap(Vessel vessel) => vessel && !vessel.PatchedConicsAttached && !vessel.LandedOrSplashed &&
                                                      VisibilityClient.CanSee(vessel) && MapViewFiltering.CheckAgainstFilter(vessel);

        private void DrawPlansOnMap()
        {
            if (_onMap.Count > 0 && !MapScreen.IsOpen) ClearMap();
            foreach (var plan in _onMap.Values)
                if (plan.Vessel) plan.Draw();
        }

        private void ClearMap()
        {
            foreach (var plan in _onMap.Values) plan.Destroy();
            _onMap.Clear();
        }
    }
}
