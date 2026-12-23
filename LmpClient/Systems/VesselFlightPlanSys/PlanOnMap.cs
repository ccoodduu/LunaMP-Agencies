using KSP.UI.Screens.Mapview;
using LmpCommon.Maneuvers;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.VesselFlightPlanSys
{
    /// <summary>
    /// The plan of a vessel that another player flies: its nodes and a dotted line for the path. KSP's solver calculates it on an object of
    /// ours, as in the pilot's game. On the vessel itself KSP would draw all of it a second time and let everybody move the nodes.
    /// </summary>
    public class PlanOnMap
    {
        private const int Samples = 48;
        private const int Interpolations = 4;
        private const float LineWidth = 5f;
        private const int NodeSize = 32;

        /// <summary>
        /// The positions arrive a bit later than the plan, and the path depends on both.
        /// </summary>
        private const float SolveAgainFor = 3f;

        private const string CaptionHeader = "{0} plans a maneuver";
        private const string CaptionBurn = "{0:0.0} m/s";

        private readonly GameObject _object;
        private readonly OrbitDriver _driver;
        private readonly PatchedConicSolver _solver;
        private readonly List<PatchRendering> _paths = new List<PatchRendering>();
        private readonly List<MapNode> _marks = new List<MapNode>();
        private PlannedManeuver[] _plan = new PlannedManeuver[0];
        private float _changedAt;
        private string _pilot;
        private Color _color;

        public Vessel Vessel { get; }

        /// <summary>
        /// The orbits after each burn, and behind an encounter
        /// </summary>
        public IEnumerable<Orbit> Paths => _paths.Select(p => p.patch);

        public Color Color => _color;

        public PlanOnMap(Vessel vessel)
        {
            Vessel = vessel;
            _object = new GameObject($"LMP plan of {vessel.id}");
            _driver = _object.AddComponent<OrbitDriver>();
            _driver.enabled = false;
            _driver.orbit = vessel.orbit;
            _solver = _object.AddComponent<PatchedConicSolver>();
            _solver.enabled = false;
        }

        public void Update(PlannedManeuver[] plan, string pilot, Color color)
        {
            _pilot = pilot;
            _color = color;
            if (!PlannedManeuver.AreSame(_plan, plan))
            {
                _plan = plan;
                _changedAt = Time.realtimeSinceStartup;
            }
            if (_paths.Count == 0 || Time.realtimeSinceStartup < _changedAt + SolveAgainFor) Solve();
        }

        public void Draw()
        {
            foreach (var path in _paths)
            {
                path.currentMainBody = Vessel.orbit.referenceBody;
                path.relativityMode = (PatchRendering.RelativityMode)GameSettings.CONIC_PATCH_DRAW_MODE;
                path.SetColor(_color);
                path.UpdatePR();
            }
            // Created after the paths, because KSP's icon for the periapsis would cover a node that is at the same place.
            while (_marks.Count < _plan.Length) _marks.Add(CreateMark(_marks.Count));
            foreach (var mark in _marks) mark.NodeUpdate();
        }

        public void Destroy()
        {
            foreach (var path in _paths) path.Terminate();
            RemoveMarks();
            if (_object) Object.Destroy(_object);
        }

        private void Solve()
        {
            _driver.orbit = Vessel.orbit;
            _solver.maneuverNodes.Clear();
            _solver.maneuverNodes.AddRange(_plan.Select(m =>
                new ManeuverNode { solver = _solver, UT = m.Time, DeltaV = new Vector3d(m.Radial, m.Normal, m.Prograde) }));
            _solver.Update();
            _solver.UpdateFlightPlan();

            // The first one is the orbit that the vessel is on, which KSP draws.
            var orbits = _solver.flightPlan.Skip(1).ToList();
            while (_paths.Count > orbits.Count)
            {
                _paths[_paths.Count - 1].Terminate();
                _paths.RemoveAt(_paths.Count - 1);
            }
            for (var i = 0; i < orbits.Count; i++)
            {
                if (i == _paths.Count)
                {
                    _paths.Add(new PatchRendering($"{_object.name}, path {i}", Samples, Interpolations, orbits[i], MapView.DottedLinesMaterial, LineWidth, false, null));
                    RemoveMarks();
                }
                _paths[i].patch = orbits[i];
            }
            if (_marks.Count > _plan.Length) RemoveMarks();
        }

        private void RemoveMarks()
        {
            foreach (var mark in _marks) mark.Terminate();
            _marks.Clear();
        }

        private MapNode CreateMark(int index)
        {
            var mark = MapNode.Create($"{_object.name}, node {index}", _color, NodeSize, true, HighLogic.LoadedScene != GameScenes.TRACKSTATION, true);
            mark.OnUpdateType += (node, type) => type.oType = MapObject.ObjectType.ManeuverNode;
            mark.OnUpdateVisible += (node, icon) =>
            {
                icon.visible = PathBehind(index) != null;
                icon.color = _color;
            };
            mark.OnUpdatePosition += node => PathBehind(index) is PatchRendering path
                ? (Vector3d)path.GetScaledSpacePointFromTA(path.patch.TrueAnomalyAtUT(_plan[index].Time), _plan[index].Time) : Vector3d.zero;
            mark.OnUpdateCaption += (node, caption) =>
            {
                caption.Header = string.Format(CaptionHeader, _pilot);
                caption.captionLine1 = string.Format(CaptionBurn, _plan[index].Size);
                caption.captionLine2 = "T " + KSPUtil.PrintTime(Planetarium.GetUniversalTime() - _plan[index].Time, 3, true);
            };
            return mark;
        }

        private PatchRendering PathBehind(int index)
        {
            var orbit = index < _solver.maneuverNodes.Count ? _solver.maneuverNodes[index].nextPatch : null;
            return orbit == null ? null : _paths.FirstOrDefault(p => p.patch == orbit);
        }
    }
}
