using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using KSP.UI.Screens;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// Moves and connects vessels, with the parts of KSP that its own cheat menu and dialogs use.
    /// </summary>
    internal static class VesselCommands
    {
        public static object Orbit(string[] args)
        {
            var vessel = FlightGlobals.ActiveVessel;
            var kilometers = Number(args[0]);
            if (vessel.parts.Any(p => p.PermanentGroundContact) && vessel.parts.Any(p => p.GroundContact && !p.PermanentGroundContact))
                LmpClient.MainSystem.Singleton.StartCoroutine(LeaveThePad(vessel, kilometers));
            else
                SetOrbit(kilometers);
            return null;
        }

        /// <summary>
        /// With ReStock a rocket that hangs in launch clamps also stands on its engines. After the jump KSP still finds them on the pad for one step, and then
        /// the rocket is "landed" in space as long as it is on rails. So it goes up a bit first.
        /// </summary>
        private static IEnumerator LeaveThePad(Vessel vessel, double kilometers)
        {
            vessel.KillPermanentGroundContact();
            vessel.SetPosition(vessel.transform.position + (Vector3)vessel.upAxis * 20);
            SetVelocity(vessel, Vector3.zero);
            for (var i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            SetOrbit(kilometers);
        }

        private static void SetOrbit(double kilometers)
        {
            var body = Planetarium.fetch.Home;
            FlightGlobals.fetch.SetShipOrbit(FlightGlobals.Bodies.IndexOf(body), 0, body.Radius + kilometers * 1000, 0, 0, 0, 0, 0);
        }

        /// <summary>
        /// Standing still so many meters above the launch pad, from where it falls.
        /// </summary>
        public static object AbovePad(string[] args)
        {
            FlightGlobals.fetch.SetVesselPosition(Planetarium.fetch.Home.flightGlobalsIndex, -0.0972, -74.5577, Number(args[0]), 0, 0, false);
            return null;
        }

        /// <summary>
        /// Around the Mun, so many kilometers high.
        /// </summary>
        public static object OrbitMun(string[] args)
        {
            var mun = FlightGlobals.Bodies.First(b => b.name == "Mun");
            FlightGlobals.fetch.SetShipOrbit(mun.flightGlobalsIndex, 0, mun.Radius + Number(args[0]) * 1000, 0, 0, 0, 0, 0);
            return null;
        }

        /// <summary>
        /// On the way back from the Mun, 300 km above Kerbin, with the lowest point of the path so many kilometers high.
        /// </summary>
        public static object FromMun(string[] args)
        {
            var body = Planetarium.fetch.Home;
            var low = body.Radius + Number(args[0]) * 1000;
            var high = 12000000.0;
            var half = (low + high) / 2;
            var eccentricity = (high - low) / (high + low);
            var anomaly = Math.Acos((1 - (body.Radius + 300000) / half) / eccentricity);
            FlightGlobals.fetch.SetShipOrbit(FlightGlobals.Bodies.IndexOf(body), eccentricity, half, 0, 0, eccentricity * Math.Sin(anomaly) - anomaly, 0, 0);
            return null;
        }

        /// <summary>
        /// Fast enough to leave the planet, from just above the atmosphere.
        /// </summary>
        public static object Escape()
        {
            var body = Planetarium.fetch.Home;
            const double eccentricity = 1.2;
            var periapsis = body.Radius + body.atmosphereDepth + 50000;
            FlightGlobals.fetch.SetShipOrbit(FlightGlobals.Bodies.IndexOf(body), eccentricity, periapsis / (1 - eccentricity), 0, 0, 0, 0, 0);
            return null;
        }

        /// <summary>
        /// Almost straight down, from just above the atmosphere.
        /// </summary>
        public static object Fall()
        {
            var body = Planetarium.fetch.Home;
            const double eccentricity = 0.95;
            var top = body.Radius + body.atmosphereDepth + 1000;
            FlightGlobals.fetch.SetShipOrbit(FlightGlobals.Bodies.IndexOf(body), eccentricity, top / (1 + eccentricity), 0, 0, Math.PI, 0, 0);
            return null;
        }

        /// <summary>
        /// The Terminate button of the tracking station.
        /// </summary>
        public static object Terminate(string[] args)
        {
            var station = UnityEngine.Object.FindObjectOfType<SpaceTracking>() ?? throw new InvalidOperationException("Not in the tracking station");
            station.SetVessel(Find(args[0]), false);
            AccessTools.Method(typeof(SpaceTracking), "OnVesselDeleteConfirm").Invoke(station, null);
            return null;
        }

        /// <summary>
        /// above &lt;latitude&gt; &lt;longitude&gt; &lt;meters&gt;: standing still so high above the ground of Kerbin, from where it falls.
        /// </summary>
        public static object Above(string[] args)
        {
            FlightGlobals.fetch.SetVesselPosition(Planetarium.fetch.Home.flightGlobalsIndex, Number(args[0]), Number(args[1]), Number(args[2]), 0, 0, false);
            return null;
        }

        /// <summary>
        /// Puts the active vessel the given meters beside another one, optionally so many meters per second slower.
        /// </summary>
        public static object Rendezvous(string[] args)
        {
            var slower = args.Length > 2 ? Number(args[2]) : 0;
            FlightGlobals.fetch.SetShipOrbitRendezvous(Find(args[0]), new Vector3d(Number(args[1]), 0, 0), new Vector3d(0, -slower, 0));
            return null;
        }

        /// <summary>
        /// Deploy, CutParachute or Repack, as with the buttons of the parachute.
        /// </summary>
        public static object Chute(string[] args)
        {
            foreach (var parachute in FlightGlobals.ActiveVessel.FindPartModulesImplementing<ModuleParachute>())
                parachute.Events[args[0]].Invoke();
            return null;
        }

        /// <summary>
        /// Our kerbal next to another player's craft presses the button to pack its parachute, and is an engineer.
        /// </summary>
        public static object PackForeign(string[] args)
        {
            var parachute = Find(args[0]).FindPartModulesImplementing<ModuleParachute>().First();
            var rules = HighLogic.CurrentGame.Parameters.CustomParams<GameParameters.AdvancedParams>();
            var skills = rules.EnableKerbalExperience;
            rules.EnableKerbalExperience = false;
            parachute.Repack();
            rules.EnableKerbalExperience = skills;
            return parachute.deploymentState.ToString();
        }

        public static string ParachuteState(ModuleParachute parachute)
        {
            // Without graphics Unity does not advance an animation that nobody sees, and KSP waits for its end.
            foreach (var animation in parachute.GetComponentsInChildren<Animation>(true)) animation.cullingType = AnimationCullingType.AlwaysAnimate;
            return parachute.deploymentState.ToString();
        }

        /// <summary>
        /// Puts a free docking port of the active vessel in front of one of the target and lets it drift in, so KSP docks them itself.
        /// </summary>
        public static object Approach(string[] args)
        {
            var vessel = FlightGlobals.ActiveVessel;
            var target = Find(args[0]);
            if (vessel.packed || target.packed) throw new InvalidOperationException("A vessel is still packed");
            var ours = FreePorts(vessel).Last();
            var theirs = FreePorts(target).First();

            PlaceInFront(vessel, ours.nodeTransform, target, theirs.nodeTransform.position, theirs.nodeTransform.forward, (float)Number(args[1]), (float)Number(args[2]));
            return ours.fsm.currentStateName + " / " + theirs.fsm.currentStateName;
        }

        /// <summary>
        /// How the free ports of the active vessel and another one are to each other: meters apart in front and to the side, degrees, m/s, and how both turn
        /// </summary>
        public static object PortGap(string[] args)
        {
            var target = Find(args[0]);
            var ours = FreePorts(FlightGlobals.ActiveVessel).Last();
            var theirs = FreePorts(target).First();
            var way = ours.nodeTransform.position - theirs.nodeTransform.position;
            var front = Vector3.Dot(way, theirs.nodeTransform.forward);
            return new Dictionary<string, object>
            {
                ["ports"] = ours.fsm.currentStateName + " / " + theirs.fsm.currentStateName, ["front"] = Math.Round(front, 3),
                ["side"] = Math.Round((way - theirs.nodeTransform.forward * front).magnitude, 3), ["degrees"] = Math.Round(Vector3.Angle(ours.nodeTransform.forward, -theirs.nodeTransform.forward), 1),
                ["speed"] = Math.Round((ours.part.Rigidbody.velocity - theirs.part.Rigidbody.velocity).magnitude, 3),
                ["turns"] = new[] { ours, theirs }.Select(p => Math.Round(p.part.Rigidbody.angularVelocity.magnitude * Mathf.Rad2Deg, 2)).ToArray(),
            };
        }

        /// <summary>
        /// Goes to a place 30 m in front of the port for the approach. The other games show each move as a straight flight, which must not lead
        /// through the target. Answers whether it is there; else it went to the side first, so call it again when the others have seen that.
        /// </summary>
        public static object LineUp(string[] args)
        {
            var target = Find(args[0]);
            var theirs = FreePorts(target).First().nodeTransform;
            return LineUp(FreePorts(FlightGlobals.ActiveVessel).Last().nodeTransform, target, theirs.position, theirs.forward);
        }

        internal static bool LineUp(Transform ours, Vessel target, Vector3 place, Vector3 outwards)
        {
            var vessel = FlightGlobals.ActiveVessel;
            if (vessel.packed || target.packed) throw new InvalidOperationException("A vessel is still packed");

            var from = ours.position - Middle(target);
            var way = place + outwards * 30 - ours.position;
            var nearest = from + way * Mathf.Clamp01(-Vector3.Dot(from, way) / way.sqrMagnitude);
            var isClear = nearest.magnitude > 15;
            if (!isClear)
            {
                outwards = Vector3.ProjectOnPlane(from, way);
                if (outwards.magnitude < 1) outwards = Vector3.ProjectOnPlane(target.transform.right, way);
                place = Middle(target);
            }
            PlaceInFront(vessel, ours, target, place, outwards.normalized, isClear ? 30 : 40, 0);
            return isClear;
        }

        internal static void PlaceInFront(Vessel vessel, Transform ours, Vessel target, Vector3 place, Vector3 outwards, float distance, float speed)
        {
            vessel.SetRotation(Quaternion.FromToRotation(ours.forward, -outwards) * vessel.transform.rotation);
            vessel.SetPosition(vessel.transform.position + place + outwards * distance - ours.position);
            SetVelocity(vessel, target.rootPart.Rigidbody.velocity - outwards * speed);
        }

        /// <summary>
        /// Moves the active vessel straight away from another one, without packing it.
        /// </summary>
        public static object Retreat(string[] args)
        {
            var vessel = FlightGlobals.ActiveVessel;
            var other = Find(args[0]);
            vessel.SetPosition(vessel.transform.position + (Middle(vessel) - Middle(other)).normalized * (float)Number(args[1]));
            SetVelocity(vessel, other.rootPart.Rigidbody.velocity);
            return null;
        }

        /// <summary>
        /// Recovers the active vessel, or the given one with the button of the tracking station.
        /// </summary>
        public static object Recover(string[] args)
        {
            if (args.Length == 0)
            {
                GameEvents.OnVesselRecoveryRequested.Fire(FlightGlobals.ActiveVessel);
                return null;
            }

            var station = UnityEngine.Object.FindObjectOfType<SpaceTracking>();
            AccessTools.Method(typeof(SpaceTracking), "SetVessel").Invoke(station, new object[] { FlightGlobals.Vessels.First(v => v.id == new Guid(args[0])), false });
            // The tracking station takes one selection in a frame, and the camera would stay with the vessel that is gone.
            AccessTools.Field(typeof(SpaceTracking), "lastSetVesselFrame").SetValue(station, -1);
            AccessTools.Method(typeof(SpaceTracking), "OnRecoverConfirm").Invoke(station, null);
            return null;
        }

        /// <summary>
        /// Puts the active vessel so many meters in front of another one on its orbit, at the same speed.
        /// </summary>
        public static object Ahead(string[] args)
        {
            var vessel = FlightGlobals.ActiveVessel;
            var other = Find(args[0]);
            if (vessel.packed || other.packed) throw new InvalidOperationException("A vessel is still packed");
            vessel.SetPosition(vessel.transform.position + Middle(other) + (Vector3)other.obt_velocity.normalized * (float)Number(args[1]) - Middle(vessel));
            SetVelocity(vessel, other.rootPart.Rigidbody.velocity);
            return null;
        }

        /// <summary>
        /// So many meters higher, without speed
        /// </summary>
        public static object Raise(string[] args)
        {
            var vessel = FlightGlobals.ActiveVessel;
            vessel.SetPosition(vessel.transform.position + (Vector3)vessel.upAxis * (float)Number(args[0]));
            SetVelocity(vessel, Vector3.zero);
            return null;
        }

        /// <summary>
        /// Lifts the active vessel by the given meters and lets it sink on its parachutes, open from the start.
        /// </summary>
        public static object Sink(string[] args)
        {
            var vessel = FlightGlobals.ActiveVessel;
            vessel.SetPosition(vessel.transform.position + (Vector3)vessel.upAxis * (float)Number(args[0]));
            SetVelocity(vessel, Vector3.zero);
            foreach (var parachute in vessel.FindPartModulesImplementing<ModuleParachute>())
            {
                parachute.deployAltitude = (float)Number(args[0]) * 2;
                parachute.part.force_activate();
                parachute.Deploy();
            }

            return null;
        }

        /// <summary>
        /// With an argument as if the vessel had hit the ground: KSP reports that before the part explodes, and then ends the flight with its window.
        /// It shows that after a minute, or as soon as the player clicks, here after three seconds.
        /// </summary>
        public static object Crash(string[] args)
        {
            var root = FlightGlobals.ActiveVessel.rootPart;
            if (args.Length > 0)
            {
                FlightLogger.fetch.endFlightWait = 3;
                GameEvents.onCrash.Fire(new EventReport(FlightEvents.CRASH, root, root.partInfo.title, "Surface"));
            }

            foreach (var part in FlightGlobals.ActiveVessel.parts.ToArray()) part.explode();
            return null;
        }

        public static object Distance(string[] args) => Vector3.Distance(Middle(FlightGlobals.ActiveVessel), Middle(Find(args[0])));

        /// <summary>
        /// How far all loaded vessels are from each other, measured in one frame.
        /// </summary>
        public static object Distances()
        {
            var ships = FlightGlobals.VesselsLoaded.OrderBy(v => v.id).ToList();
            return new Dictionary<string, object>
            {
                ["ut"] = Planetarium.GetUniversalTime(),
                ["pairs"] = ships.SelectMany((a, i) => ships.Skip(i + 1).Select(b => new { Key = $"{a.id} {b.id}", Value = Vector3.Distance(Middle(a), Middle(b)) }))
                    .ToDictionary(p => p.Key, p => p.Value),
            };
        }

        public static object Undock(string[] args)
        {
            var port = FlightGlobals.ActiveVessel.FindPartModulesImplementing<ModuleDockingNode>()
                .FirstOrDefault(p => p.Events["Undock"].active) ?? throw new InvalidOperationException(
                "No port offers to undock: " + string.Join(", ", ((List<string>)Ports()).ToArray()));
            port.Undock();
            return port.fsm.currentStateName;
        }

        public static object Ports() => FlightGlobals.VesselsLoaded.SelectMany(v => v.FindPartModulesImplementing<ModuleDockingNode>())
            .Select(p => p.fsm?.currentStateName).ToList();

        public static object PortsOf(Vessel vessel) => vessel.FindPartModulesImplementing<ModuleDockingNode>()
            .GroupBy(p => p.part.flightID).ToDictionary(g => g.Key, g => g.First().fsm?.currentStateName);

        /// <summary>
        /// For one physics step, the docked ports are two meters apart.
        /// </summary>
        public static object PullPortsApart(string[] args)
        {
            foreach (var port in FlightGlobals.VesselsLoaded.SelectMany(v => v.FindPartModulesImplementing<ModuleDockingNode>()).Where(p => p.state == "Docked (dockee)"))
            {
                var place = port.nodeTransform.localPosition;
                port.nodeTransform.position += port.nodeTransform.forward * 2;
                port.fsm.FixedUpdateFSM();
                port.nodeTransform.localPosition = place;
            }
            return Ports();
        }

        /// <summary>
        /// Sends the active vessel so that the other games build it again, as after an experiment.
        /// </summary>
        public static object Resend(string[] args)
        {
            LmpClient.Systems.VesselProtoSys.VesselProtoSystem.Singleton.MessageSender.SendVesselMessage(FlightGlobals.ActiveVessel, true, "Test");
            return null;
        }

        /// <summary>
        /// Whether KSP moves the vessel, and which parts LMP protects because they belong to somebody else.
        /// </summary>
        public static object Forces(string[] args)
        {
            var vessel = Find(args[0]);
            return $"integrator {(vessel.GetComponent<FlightIntegrator>()?.enabled == true ? "on" : "off")}, " +
                $"{vessel.parts.Count(p => float.IsPositiveInfinity(p.crashTolerance))} of {vessel.parts.Count} parts immortal, root {float.IsPositiveInfinity(vessel.rootPart.crashTolerance)}";
        }

        /// <summary>
        /// Moves a kerbal to the other one of two docked vessels.
        /// </summary>
        public static object Transfer(string[] args)
        {
            var vessel = FlightGlobals.ActiveVessel;
            var from = vessel.parts.First(p => p.protoModuleCrew.Any(c => c.name == args[0]));
            var to = vessel.parts.First(p => p.missionID != from.missionID && p.protoModuleCrew.Count < p.CrewCapacity);
            var kerbal = from.protoModuleCrew.First(c => c.name == args[0]);
            // As the button of the hatch does.
            var hatch = CrewHatchController.fetch;
            hatch.overrideTransfer = false;
            GameEvents.onAttemptTransfer.Fire(kerbal, from, hatch);
            if (hatch.overrideTransfer) return null;
            var transfer = CrewTransfer.Create(from, kerbal, delegate { });
            transfer.MoveCrewTo(to);
            return to.flightID;
        }

        /// <summary>
        /// The Fly button of the tracking station.
        /// </summary>
        public static object Fly(string[] args)
        {
            var station = UnityEngine.Object.FindObjectOfType<SpaceTracking>() ?? throw new InvalidOperationException("Not in the tracking station");
            AccessTools.Method(typeof(SpaceTracking), "FlyVessel").Invoke(station, new object[] { Find(args[0]) });
            return null;
        }

        /// <summary>
        /// The active kerbal takes a free external seat, like the button of the seat. Optional: after how many seconds the connection ends.
        /// </summary>
        public static object Board(string[] args)
        {
            var seat = Find(args[0]).FindPartModulesImplementing<KerbalSeat>().First(s => s.Occupant == null);
            seat.BoardSeat();
            if (seat.Occupant == null) throw new InvalidOperationException("KSP refused the seat");
            if (args.Length > 1)
                LmpClient.Utilities.CoroutineUtil.StartDelayedRoutine("EndConnection", LmpClient.MainSystem.Singleton.DisconnectFromGame, (float)Number(args[1]));
            return null;
        }

        public static object LeaveSeat(string[] args)
        {
            Occupied().First(s => s.Occupant.protoModuleCrew[0].name == args[0]).Occupant.FindModuleImplementing<KerbalEVA>().OnDeboardSeat();
            return null;
        }

        public static object Seated() => Occupied().Select(s => s.Occupant.protoModuleCrew[0].name).ToList();

        private static IEnumerable<KerbalSeat> Occupied() => FlightGlobals.VesselsLoaded
            .SelectMany(v => v.FindPartModulesImplementing<KerbalSeat>()).Where(s => s.Occupant != null);

        public static object Toggle(string[] args)
        {
            Find(args[0]).ActionGroups.ToggleGroup((KSPActionGroup)Enum.Parse(typeof(KSPActionGroup), args[1]));
            return null;
        }

        public static object OpenFairings(string[] args)
        {
            foreach (var fairing in Find(args[0]).FindPartModulesImplementing<ModuleProceduralFairing>()) fairing.DeployFairing();
            return null;
        }

        public static List<string> Fairings(Vessel vessel) => vessel.loaded
            ? vessel.FindPartModulesImplementing<ModuleProceduralFairing>()
                .Select(f => Traverse.Create(f).Field("fsm").GetValue<KerbalFSM>()?.currentStateName).ToList()
            : vessel.protoVessel?.protoPartSnapshots.SelectMany(p => p.modules).Where(m => m.moduleName == nameof(ModuleProceduralFairing))
                .Select(m => m.moduleValues.GetValue("fsm")).ToList();

        public static Dictionary<string, string> Seats(Vessel vessel)
        {
            var seats = new Dictionary<string, string>();
            if (vessel.loaded)
                foreach (var part in vessel.parts)
                    foreach (var kerbal in part.protoModuleCrew) seats[kerbal.name] = $"{part.partInfo.name} {part.flightID}";
            else if (vessel.protoVessel != null)
                foreach (var part in vessel.protoVessel.protoPartSnapshots)
                    foreach (var kerbal in part.protoModuleCrew) seats[kerbal.name] = $"{part.partName} {part.flightID}";
            return seats;
        }

        internal static Vessel Find(string id) => FlightGlobals.Vessels.First(v => v.id == new Guid(id));

        /// <summary>
        /// From the bottom of the vessel to the top.
        /// </summary>
        internal static IEnumerable<ModuleDockingNode> FreePorts(Vessel vessel) => vessel.FindPartModulesImplementing<ModuleDockingNode>()
            .Where(p => p.fsm.currentStateName == "Ready")
            .OrderBy(p => Vector3.Dot(p.nodeTransform.position - vessel.transform.position, vessel.transform.up));

        /// <summary>
        /// Vessel.CoM is not updated for the vessels of other players.
        /// </summary>
        private static Vector3 Middle(Vessel vessel) =>
            vessel.parts.Aggregate(Vector3.zero, (sum, part) => sum + part.transform.position) / vessel.parts.Count;

        private static void SetVelocity(Vessel vessel, Vector3 velocity)
        {
            foreach (var part in vessel.parts.Where(p => p.Rigidbody != null))
            {
                part.Rigidbody.velocity = velocity;
                part.Rigidbody.angularVelocity = Vector3.zero;
            }
        }

        internal static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);
    }
}
