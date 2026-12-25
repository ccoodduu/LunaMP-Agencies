using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// Flies the active vessel as a beginner would who does what the first missions say: it holds a direction with SAS, turns the engine on and off, and
    /// goes to the next stage. Nothing is cheated.
    /// </summary>
    internal static class Autopilot
    {
        private enum Task { None, Ascend, Circle, Raise, Maneuver, Capture, Slow, Fall, Land }

        private static Task _task;
        private static string _then;
        private static double _target;
        private static bool _leans, _hasLeant, _follows;
        private static bool _stopsEngine;
        private static bool _steersHome;
        private static float _stagedAt, _brokeAt, _swayedAt;
        private static float _toldAt;
        private static double _speedBefore, _maxG, _maxHeat, _maxOff;
        private static string _hottest;
        private static Vector3 _course;
        private static double? _touchedAt, _slowAt;
        private static double _pressAt, _left;
        private static int _parts;
        private static readonly List<string> Log = new List<string>();
        private static Watch _watch;
        private static Vessel Ship => FlightGlobals.ActiveVessel;
        private static CelestialBody Body => Ship.mainBody;

        /// <summary>
        /// up &lt;km&gt; [&lt;keep burning&gt;] | orbit &lt;km&gt; | raise &lt;km&gt; | maneuver | capture &lt;km&gt; | home &lt;periapsis in km&gt; [&lt;hands off&gt;] | fall [&lt;km for the parachute&gt;|handsoff] | land | dropto &lt;stage&gt; | still | stop
        /// </summary>
        public static object Run(string[] args)
        {
            Log.Clear();
            _maxG = _maxHeat = _maxOff = 0;
            _toldAt = 0;
            _touchedAt = _slowAt = null;
            _stagedAt = _brokeAt = _swayedAt = 0;
            _parts = Ship.parts.Count;
            _watch = _watch ?? new Watch();
            _target = args.Length > 1 && double.TryParse(args[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var km) ? km * 1000 : 0;
            _pressAt = args[0] == "fall" && _target > 0 ? _target : 10000;
            _then = null;
            switch (args[0])
            {
                case "up":
                case "orbit":
                    _leans = args[0] == "orbit";
                    _hasLeant = _follows = false;
                    _stopsEngine = args.Length < 3;
                    _task = Task.Ascend;
                    if (_leans) _then = "circle";
                    Throttle(1);
                    Hold(Ship.transform.up);
                    if (Ship.situation == Vessel.Situations.PRELAUNCH) NextStage("launch");
                    break;
                case "raise":
                    _task = Task.Raise;
                    break;
                case "maneuver":
                    _task = Task.Maneuver;
                    _left = double.MaxValue;
                    break;
                case "capture":
                    _task = Task.Capture;
                    break;
                case "home":
                    _steersHome = args.Length < 3;
                    _task = Task.Slow;
                    break;
                case "fall":
                    _steersHome = !args.Contains("handsoff");
                    _task = Task.Fall;
                    break;
                case "land":
                    _task = Task.Land;
                    break;
                case "dropto":
                    DropTo(int.Parse(args[1]));
                    break;
                case "still":
                    foreach (var part in Ship.parts.Where(p => p.Rigidbody))
                    {
                        part.Rigidbody.velocity = Ship.rootPart.Rigidbody.velocity;
                        part.Rigidbody.angularVelocity = Vector3.zero;
                    }
                    break;
                default:
                    Stop("stopped");
                    break;
            }

            return null;
        }

        public static object State()
        {
            var ship = Ship;
            if (!HighLogic.LoadedSceneIsFlight || !ship) return new Dictionary<string, object> { ["task"] = "None", ["log"] = Log.ToList() };
            var orbit = ship.orbit;
            return new Dictionary<string, object>
            {
                ["task"] = _task.ToString(), ["log"] = Log.ToList(), ["situation"] = ship.situation.ToString(), ["sas"] = ship.Autopilot.CanSetMode(VesselAutopilot.AutopilotMode.StabilityAssist), ["body"] = Body.name,
                ["height"] = Math.Round(ship.altitude), ["ap"] = Math.Round(orbit.ApA), ["pe"] = Math.Round(orbit.PeA), ["speed"] = Math.Round(ship.srfSpeed, 1),
                ["left"] = ship.VesselDeltaV == null ? 0 : Math.Round(ship.VesselDeltaV.TotalDeltaVVac), ["stage"] = ship.currentStage, ["maxG"] = Math.Round(_maxG, 1),
                ["maxHeat"] = Math.Round(_maxHeat, 2), ["hottest"] = _hottest, ["maxOff"] = Math.Round(_maxOff), ["touchedAt"] = _touchedAt == null ? (object)null : Math.Round(_touchedAt.Value, 1), ["slowAt"] = _slowAt == null ? (object)null : Math.Round(_slowAt.Value), ["parts"] = ship.parts.Count,
                ["airAt"] = Body.atmosphere && orbit.PeA < Body.atmosphereDepth && orbit.ApA > Body.atmosphereDepth
                    ? orbit.GetNextTimeOfRadius(Planetarium.GetUniversalTime(), Body.Radius + Body.atmosphereDepth) : (object)null,
                ["leavesAt"] = orbit.patchEndTransition == Orbit.PatchTransitionType.FINAL || orbit.patchEndTransition == Orbit.PatchTransitionType.INITIAL ? (object)null : orbit.UTsoi,
                ["lowAt"] = Planetarium.GetUniversalTime() + orbit.timeToPe, ["topAt"] = Planetarium.GetUniversalTime() + orbit.timeToAp,
                ["upright"] = Math.Round(Vector3.Dot(ship.ReferenceTransform.up, ship.upAxis), 2), ["throttle"] = Math.Round(FlightInputHandler.state.mainThrottle, 2),
                ["crew"] = ship.GetVesselCrew().Select(k => k.name).ToList(),
            };
        }

        public static void FixedUpdate()
        {
            if (_task == Task.None || !HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready || !Ship || Ship.packed) return;
            if (Ship.state == Vessel.State.DEAD || Ship.parts.Count == 0)
            {
                Stop("the ship is destroyed");
                return;
            }

            _maxG = Math.Max(_maxG, Ship.geeForce);
            foreach (var part in Ship.parts.Where(p => p.skinTemperature / p.skinMaxTemp > _maxHeat))
            {
                _maxHeat = part.skinTemperature / part.skinMaxTemp;
                _hottest = part.partInfo.name;
            }

            CountParts();
            Tell();
            switch (_task)
            {
                case Task.Ascend: Ascend(); break;
                case Task.Circle: Circle(); break;
                case Task.Raise: Raise(); break;
                case Task.Maneuver: Maneuver(); break;
                case Task.Capture: Capture(); break;
                case Task.Slow: Slow(); break;
                case Task.Fall: Fall(); break;
                case Task.Land: Land(); break;
            }
        }

        /// <summary>
        /// Every 15 seconds where the ship is, and how far its nose is from where it should point
        /// </summary>
        private static void Tell()
        {
            var isAscent = _task == Task.Ascend && Ship.srfSpeed > 100;
            if (isAscent && Ship.altitude < 60000) _maxOff = Math.Max(_maxOff, Facing(_course));
            if (_task != Task.None && Facing(_course) > 15 && Since(ref _swayedAt) > 3)
            {
                _swayedAt = Time.time;
                Say($"{Facing(_course):0} degrees off, {Steering()}");
            }

            if (_task == Task.Slow || Since(ref _toldAt) < 15) return;
            _toldAt = Time.time;
            Say($"{Ship.altitude / 1000:0.0} km, {Ship.srfSpeed:0} m/s, Ap {Ship.orbit.ApA / 1000:0} km, Pe {Ship.orbit.PeA / 1000:0} km" + (isAscent ? $", {Facing(_course):0} degrees off course" : "") +
                (Ship.altitude < 40000 ? $", {Facing(Ship.srf_velocity):0} degrees across the wind, drag {Drag()}" : ""));
        }

        /// <summary>
        /// How fast the ship turns in degrees a second, what the controls do about it, and whether they can
        /// </summary>
        private static string Steering()
        {
            var turns = Ship.ReferenceTransform.InverseTransformDirection(Ship.rootPart.Rigidbody.angularVelocity) * Mathf.Rad2Deg;
            var controls = Ship.ctrlState;
            Ship.GetConnectedResourceTotals(PartResourceLibrary.ElectricityHashcode, out var power, out var most);
            var bends = Ship.parts.Max(p => Quaternion.Angle(p.transform.rotation, Ship.rootPart.transform.rotation * p.orgRot));
            return $"turns {turns.x:0.0} {turns.z:0.0} rolls {turns.y:0.0}, controls {controls.pitch:0.00} {controls.yaw:0.00} {controls.roll:0.00}, power {power:0} of {most:0}, " +
                $"{(Ship.IsControllable ? "" : "not ")}controllable, bends {bends:0} degrees, {Engines.Count(e => e.EngineIgnited && !e.flameout)} engines run";
        }

        /// <summary>
        /// In kN, and what has the most of it
        /// </summary>
        private static string Drag()
        {
            var drag = Ship.parts.Select(p => new { p.partInfo.name, Force = p.dragScalar + p.FindModulesImplementing<ModuleLiftingSurface>().Sum(w => w.dragScalar) }).ToArray();
            return $"{drag.Sum(d => d.Force):0} kN ({string.Join(", ", drag.GroupBy(d => d.name).OrderByDescending(g => g.Sum(d => d.Force)).Take(4).Select(g => $"{g.Sum(d => d.Force):0} {g.Count()} {g.Key}").ToArray())})";
        }

        private static void Ascend()
        {
            Hold(!_leans ? Direction(0) : Body.atmosphere ? TurnInTheAir() : Direction(Mathf.Lerp(0, 80, Mathf.InverseLerp(200, 2000, (float)Ship.heightFromTerrain))));
            StageWhenEmpty();
            var needed = Ship.orbit.ApA < _target;
            if (_stopsEngine) Throttle(needed ? 1 : 0);
            if (needed && !OutOfFuel) return;
            if (Body.atmosphere && Ship.altitude < Body.atmosphereDepth && _leans) return;
            if (!_leans && _stopsEngine is false && !OutOfFuel) return;
            if (!_leans && Ship.verticalSpeed > 0) return;

            Say($"{(_leans ? "above the air" : "at the top")}: {Ship.altitude / 1000:0.0} km, Ap {Ship.orbit.ApA / 1000:0} km, {Left()}");
            _task = _then == "circle" ? Task.Circle : Task.None;
        }

        /// <summary>
        /// At 100 m/s it leans 10 degrees to the east, and then the nose stays on the yellow circle. Across the wind a ship loses most of its speed.
        /// When the highest point of the way is near, the nose goes above the circle, or a weak stage would come down again.
        /// </summary>
        private static Vector3 TurnInTheAir()
        {
            _hasLeant |= Ship.srfSpeed > 100;
            if (!_hasLeant) return Ship.upAxis;
            _follows |= Vector3.Angle(Ship.srf_velocity, Ship.upAxis) > 8;
            if (!_follows) return Direction(10);
            var way = (Vector3)(Ship.altitude > 36000 ? Ship.obt_velocity : Ship.srf_velocity);
            var untilTop = Ship.verticalSpeed > 0 ? (float)Ship.orbit.timeToAp : 0;
            var above = Ship.altitude < 8000 || Ship.orbit.ApA >= _target ? 0 : Mathf.Clamp(40 - untilTop, 0, 25);
            return Vector3.RotateTowards(way.normalized, Ship.upAxis, above * Mathf.Deg2Rad, 0);
        }

        private static void Circle()
        {
            var orbit = Ship.orbit;
            // A minute before the top, as the mission says. Rising again after the top, or falling already, it burns with the nose above the horizon.
            var nose = Mathf.Clamp((float)(-Ship.verticalSpeed * 0.4), Ship.verticalSpeed > 0 ? 0 : -5, 40);
            Hold(Direction(90 - nose));
            StageWhenEmpty();
            var burning = FlightInputHandler.state.mainThrottle > 0;
            var isTime = orbit.timeToAp < 60 || orbit.timeToAp > orbit.timeToPe;
            var safe = Body.atmosphere ? Body.atmosphereDepth + 1000 : 8000;
            if (orbit.PeA > safe || OutOfFuel || orbit.ApA > _target * 3)
            {
                Stop($"in an orbit: Ap {orbit.ApA / 1000:0} km, Pe {orbit.PeA / 1000:0} km, {Left()}");
                return;
            }

            if (burning || isTime && Facing(Direction(90 - nose)) < 10) Throttle(orbit.PeA > safe - 20000 ? 0.4f : 1);
        }

        /// <summary>
        /// Holds the nose on the blue mark, and burns the one half before the node and the other half after it
        /// </summary>
        private static void Maneuver()
        {
            var node = Ship.patchedConicSolver.maneuverNodes.FirstOrDefault();
            if (node == null)
            {
                Stop("there is no maneuver");
                return;
            }

            var burn = node.GetBurnVector(Ship.orbit);
            var direction = (Vector3)burn.normalized;
            Hold(direction);
            StageWhenEmpty();
            var burning = FlightInputHandler.state.mainThrottle > 0;
            // The mark runs away when almost nothing is left.
            if (OutOfFuel || burn.magnitude < 0.5 || burning && burn.magnitude < 20 && burn.magnitude > _left + 0.5)
            {
                node.RemoveSelf();
                Stop($"flew the maneuver, {burn.magnitude:0.0} m/s of it are missing: Ap {Ship.orbit.ApA / 1000:0} km, Pe {Ship.orbit.PeA / 1000:0} km, {Left()}");
                return;
            }

            _left = Math.Min(_left, burn.magnitude);
            var strength = Math.Max(Strength(), 0.1);
            if (burning || node.UT - Planetarium.GetUniversalTime() < burn.magnitude / strength / 2 && Facing(direction) < 5) Throttle(Mathf.Clamp((float)(burn.magnitude / strength), 0.05f, 1));
        }

        /// <summary>
        /// Brakes around the lowest point until the way closes around the body
        /// </summary>
        private static void Capture()
        {
            var orbit = Ship.orbit;
            Hold(-Ship.obt_velocity.normalized);
            StageWhenEmpty();
            if (orbit.eccentricity < 1 && orbit.ApA < _target || OutOfFuel)
            {
                Stop($"around {Body.name}: Ap {orbit.ApA / 1000:0} km, Pe {orbit.PeA / 1000:0} km, {Left()}");
                return;
            }

            var lowest = Body.Radius + orbit.PeA;
            var needed = Math.Sqrt(Body.gravParameter * (2 / lowest - 1 / orbit.semiMajorAxis)) - Math.Sqrt(Body.gravParameter * (2 / lowest - 2 / (lowest + Body.Radius + _target)));
            if (FlightInputHandler.state.mainThrottle > 0 || orbit.timeToPe < needed / Math.Max(Strength(), 0.1) / 2 && Facing(-Ship.obt_velocity.normalized) < 5) Throttle(1);
        }

        /// <summary>
        /// Burns forwards until the highest point of the orbit is so high
        /// </summary>
        private static void Raise()
        {
            Hold(Ship.obt_velocity.normalized);
            StageWhenEmpty();
            if (Facing(Ship.obt_velocity.normalized) < 5) Throttle(1);
            if (Ship.orbit.ApA >= _target || OutOfFuel) Stop($"higher: Ap {Ship.orbit.ApA / 1000:0} km, Pe {Ship.orbit.PeA / 1000:0} km, {Left()}");
        }

        private static void Slow()
        {
            Hold(-Ship.obt_velocity.normalized);
            StageWhenEmpty();
            if (Facing(-Ship.obt_velocity.normalized) < 5) Throttle(1);
            if (Ship.orbit.PeA > _target && !OutOfFuel) return;
            Throttle(0);
            Say($"slowed down: Pe {Ship.orbit.PeA / 1000:0} km, {Left()}");
            _task = Task.Fall;
        }

        /// <summary>
        /// Drops the tank above the air, turns the heat shield forwards, and presses for the parachutes while it falls. KSP opens them as soon as it is safe
        /// </summary>
        private static void Fall()
        {
            if (Ship.LandedOrSplashed)
            {
                if (_touchedAt == null)
                {
                    _touchedAt = _speedBefore;
                    Say($"touched the {(Ship.Splashed ? "water" : "ground")} with {_speedBefore:0.0} m/s");
                }

                if (Ship.srfSpeed < 0.5) Stop("home");
                return;
            }

            _speedBefore = Ship.srfSpeed;
            var chutesNext = StageWith<ModuleParachute>();
            if (Ship.currentStage > chutesNext + 1 && Since(ref _stagedAt) > 2 && (Ship.altitude < 140000 || Ship.orbit.PeA < 70000)) NextStage("drops the tank");
            if (Ship.currentStage <= chutesNext + 1 && Ship.verticalSpeed < 0 && Ship.altitude < _pressAt && Ship.currentStage > chutesNext && Since(ref _stagedAt) > 2) NextStage("parachutes");
            if (_slowAt == null && Ship.currentStage <= chutesNext && Ship.srfSpeed < 15)
            {
                _slowAt = Ship.heightFromTerrain;
                Say($"slower than 15 m/s, {_slowAt:0} m above the ground");
            }

            if (_steersHome && Ship.currentStage > chutesNext) Hold(-Ship.srf_velocity.normalized);
            else Ship.ActionGroups.SetGroup(KSPActionGroup.SAS, false);
        }

        /// <summary>
        /// Down on a world without air: first the speed along the ground, as far as the engine is not needed against the fall
        /// </summary>
        private static void Land()
        {
            if (Ship.LandedOrSplashed)
            {
                Throttle(0);
                Hold(Ship.upAxis);
                if (_touchedAt == null)
                {
                    _touchedAt = _speedBefore;
                    Say($"touched {Body.name} with {_speedBefore:0.0} m/s, {Left()}");
                }

                if (Ship.srfSpeed < 0.2) Stop("stands");
                return;
            }

            _speedBefore = Ship.srfSpeed;
            Ship.ActionGroups.SetGroup(KSPActionGroup.Gear, true);
            var up = (Vector3)Ship.upAxis;
            var along = Vector3.ProjectOnPlane(Ship.srf_velocity, up);
            var gravity = Body.gravParameter / Math.Pow(Body.Radius + Ship.altitude, 2);
            var strength = Strength();
            var height = Math.Max(0, Ship.heightFromTerrain - 6);
            var sinks = Math.Min(Math.Sqrt(2 * 0.5 * Math.Max(0.1, strength - gravity) * height), Math.Max(2, height / (along.magnitude / (0.8 * strength) + 4)));
            if (height < 15) sinks = 1.5;
            var lift = Mathf.Clamp((float)(gravity + (-sinks - Ship.verticalSpeed) * 0.8), 0, (float)strength);
            var side = Mathf.Min(along.magnitude * 0.5f, Mathf.Sqrt(Mathf.Max(0, (float)(strength * strength) - lift * lift)));
            if (height < 200) side = Mathf.Min(side, lift * 0.5f);
            var wanted = up * lift - along.normalized * side;
            var direction = wanted.magnitude > 0.05f ? wanted.normalized : up;
            Hold(direction);
            Throttle(Facing(direction) < 20 ? (float)(wanted.magnitude / Math.Max(strength, 0.1)) : 0);
        }

        /// <summary>
        /// To the east, so many degrees from straight up
        /// </summary>
        private static Vector3 Direction(float angle)
        {
            var up = (Vector3)Ship.upAxis;
            var east = (Vector3)Ship.east;
            if (_task == Task.Circle) east = Vector3.ProjectOnPlane(Ship.obt_velocity, up).normalized;
            return Quaternion.AngleAxis(angle, Vector3.Cross(up, east)) * up;
        }

        private static float Facing(Vector3 direction) => Vector3.Angle(Ship.ReferenceTransform.up, direction);

        /// <summary>
        /// Turns as KSP's button Prograde does, which slows the turn down in time. To hold another place again and again makes a heavy ship swing more and more.
        /// </summary>
        private static void Hold(Vector3 direction)
        {
            _course = direction;
            var pilot = Ship.Autopilot;
            if (!Ship.ActionGroups[KSPActionGroup.SAS]) Ship.ActionGroups.SetGroup(KSPActionGroup.SAS, true);
            if (!pilot.Enabled || pilot.Mode != VesselAutopilot.AutopilotMode.StabilityAssist) pilot.Enable(VesselAutopilot.AutopilotMode.StabilityAssist);
            pilot.SAS.lockedMode = false;
            pilot.SAS.SetTargetOrientation(direction, false);
        }

        private static void Throttle(float value) => FlightInputHandler.state.mainThrottle = value;

        private static IEnumerable<ModuleEngines> Engines => Ship.FindPartModulesImplementing<ModuleEngines>();

        private static bool OutOfFuel => Engines.All(e => e.EngineIgnited ? e.flameout : e.part.inverseStage >= Ship.currentStage);

        private static double Strength() => Engines.Where(e => e.EngineIgnited && !e.flameout).Sum(e => e.maxThrust * e.thrustPercentage / 100) / Ship.totalMass;

        private static void StageWhenEmpty()
        {
            if (OutOfFuel || Since(ref _stagedAt) < 2) return;
            var empty = Engines.Where(e => e.EngineIgnited && e.flameout).ToArray();
            if (empty.Length > 0) NextStage($"{empty.Length} empty");
            else if (Engines.All(e => !e.EngineIgnited)) NextStage("no engine runs");
        }

        private static int StageWith<T>() where T : PartModule =>
            Ship.parts.Where(p => p.FindModuleImplementing<T>() != null).Select(p => p.inverseStage).DefaultIfEmpty(-1).Max();

        private static void NextStage(string why)
        {
            _stagedAt = Time.time;
            KSP.UI.Screens.StageManager.ActivateNextStage();
            _parts = 0;
            Say($"stage {Ship.currentStage} ({why}) at {Ship.altitude / 1000:0.0} km, {Ship.srfSpeed:0} m/s");
        }

        /// <summary>
        /// As if the stages below that one were used up. Their boosters would burn in space too, so they only leave.
        /// </summary>
        private static void DropTo(int stage)
        {
            _task = Task.None;
            foreach (var decoupler in Ship.parts.Where(p => p.inverseStage == stage).SelectMany(p => p.FindModulesImplementing<ModuleDecouple>()).ToArray()) decoupler.Decouple();
            foreach (var engine in Ship.parts.Where(p => p.inverseStage == stage).SelectMany(p => p.FindModulesImplementing<ModuleEngines>()))
            {
                engine.part.force_activate();
                engine.Activate();
            }

            Throttle(0);
            Say($"only {Ship.parts.Count} parts are left, {Left()}");
        }

        private static float Since(ref float moment) => Time.time - moment;

        /// <summary>
        /// Parts that leave without a stage broke off.
        /// </summary>
        private static void CountParts()
        {
            if (Since(ref _stagedAt) < 1)
            {
                _parts = Ship.parts.Count;
                return;
            }

            if (Ship.parts.Count < _parts && Since(ref _brokeAt) > 1)
            {
                _brokeAt = Time.time;
                Say($"LOST {_parts - Ship.parts.Count} parts at {Ship.altitude / 1000:0.0} km, {Ship.srfSpeed:0} m/s");
            }

            _parts = Ship.parts.Count;
        }

        private static string Left() => $"{Ship.VesselDeltaV?.TotalDeltaVVac ?? 0:0} m/s left";

        private static void Say(string text) => Log.Add($"{Ship.missionTime:0} s: {text}");

        /// <summary>KSP's events do not take a static method.</summary>
        private class Watch
        {
            public Watch()
            {
                GameEvents.onPartJointBreak.Add((joint, force) =>
                {
                    if (joint?.Child && joint.Child.vessel == Ship) Say($"joint of {joint.Child.partInfo.name} broke with {force:0}, stage {joint.Child.inverseStage} at {Ship.altitude / 1000:0.0} km");
                });
                GameEvents.onCollision.Add(report => Say($"{report.origin?.partInfo?.name} hit {report.other} at {Ship?.altitude / 1000:0.0} km"));
            }
        }

        private static void Stop(string why)
        {
            _task = Task.None;
            if (Ship && Ship.state != Vessel.State.DEAD)
            {
                Throttle(0);
                if (Ship.Autopilot.Enabled) Ship.Autopilot.Enable(VesselAutopilot.AutopilotMode.StabilityAssist);  // It holds the place of now again.
            }

            Say(why);
        }
    }
}
