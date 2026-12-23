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
            var body = Planetarium.fetch.Home;
            FlightGlobals.fetch.SetShipOrbit(FlightGlobals.Bodies.IndexOf(body), 0, body.Radius + Number(args[0]) * 1000, 0, 0, 0, 0, 0);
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

            var turn = Quaternion.FromToRotation(ours.nodeTransform.forward, -theirs.nodeTransform.forward);
            vessel.SetRotation(turn * vessel.transform.rotation);
            var goal = theirs.nodeTransform.position + theirs.nodeTransform.forward * (float)Number(args[1]);
            vessel.SetPosition(vessel.transform.position + goal - ours.nodeTransform.position);
            var velocity = target.rootPart.Rigidbody.velocity - theirs.nodeTransform.forward * (float)Number(args[2]);
            SetVelocity(vessel, velocity);
            return ours.fsm.currentStateName + " / " + theirs.fsm.currentStateName;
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
        /// Moves a kerbal to the other one of two docked vessels.
        /// </summary>
        public static object Transfer(string[] args)
        {
            var vessel = FlightGlobals.ActiveVessel;
            var from = vessel.parts.First(p => p.protoModuleCrew.Any(c => c.name == args[0]));
            var to = vessel.parts.First(p => p.missionID != from.missionID && p.protoModuleCrew.Count < p.CrewCapacity);
            var transfer = CrewTransfer.Create(from, from.protoModuleCrew.First(c => c.name == args[0]), delegate { });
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
        /// The active kerbal takes a free external seat, like the button of the seat.
        /// </summary>
        public static object Board(string[] args)
        {
            var seat = Find(args[0]).FindPartModulesImplementing<KerbalSeat>().First(s => s.Occupant == null);
            seat.BoardSeat();
            if (seat.Occupant == null) throw new InvalidOperationException("KSP refused the seat");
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
        private static IEnumerable<ModuleDockingNode> FreePorts(Vessel vessel) => vessel.FindPartModulesImplementing<ModuleDockingNode>()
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

        private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);
    }
}
