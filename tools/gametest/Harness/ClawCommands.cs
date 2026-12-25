using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace LmpTestHarness
{
    internal static class ClawCommands
    {
        private static ModuleGrappleNode Claw => FlightGlobals.ActiveVessel.FindPartModuleImplementing<ModuleGrappleNode>()
            ?? throw new InvalidOperationException("The active vessel has no claw");

        /// <summary>
        /// The states of all claws nearby.
        /// </summary>
        public static object States() => FlightGlobals.VesselsLoaded.SelectMany(v => v.FindPartModulesImplementing<ModuleGrappleNode>())
            .Select(c => Traverse.Create(c).Field("fsm").GetValue<KerbalFSM>()?.currentStateName).ToList();

        /// <summary>
        /// Opens the claw, like the button in the menu of the part.
        /// </summary>
        public static object Arm()
        {
            var arm = Claw.part.FindModuleImplementing<ModuleAnimateGeneric>();
            if (arm.animSwitch) arm.Toggle();
            return null;
        }

        /// <summary>
        /// Goes to a place in front of the target, see <see cref="VesselCommands.LineUp(string[])"/>.
        /// </summary>
        public static object LineUp(string[] args)
        {
            var target = VesselCommands.Find(args[0]);
            var hit = Places(target, args.Length > 1).First();
            return VesselCommands.LineUp(Claw.nodeTransform, target, hit.point, hit.normal);
        }

        /// <summary>
        /// Puts the claw of the active vessel in front of a flat place on the side of the target and lets it drift in. The distance and the
        /// speed are the arguments. With a fourth one it goes for a docking port.
        /// </summary>
        public static object Grab(string[] args)
        {
            var target = VesselCommands.Find(args[0]);
            var hit = Places(target, args.Length > 3).First();
            VesselCommands.PlaceInFront(FlightGlobals.ActiveVessel, Claw.nodeTransform, target, hit.point, hit.normal, Number(args[1]), Number(args[2]));
            return FlightGlobals.GetPartUpwardsCached(hit.transform.gameObject).partInfo.name;
        }

        /// <summary>
        /// With a number the game hangs for so many seconds right after that, before the next step of the physics.
        /// </summary>
        public static object Release(string[] args)
        {
            var claw = Claw;
            if (!claw.Events["Release"].active) throw new InvalidOperationException("The claw does not offer to release: " + string.Join(", ", ((List<string>)States()).ToArray()));
            claw.Release();
            if (args.Length > 0) System.Threading.Thread.Sleep((int)(VesselCommands.Number(args[0]) * 1000));
            return null;
        }

        private static IEnumerable<RaycastHit> Places(Vessel target, bool port)
        {
            foreach (var node in VesselCommands.FreePorts(target).Where(_ => port).Select(p => p.nodeTransform))
                if (Physics.Raycast(node.position + node.forward * 20, -node.forward, out var hit, 21, LayerUtil.DefaultEquivalent) &&
                    FlightGlobals.GetPartUpwardsCached(hit.transform.gameObject)?.FindModuleImplementing<ModuleDockingNode>()?.nodeTransform == node)
                    yield return hit;
            if (port) yield break;

            var cabin = target.parts.OrderByDescending(p => p.CrewCapacity).First().transform;
            for (var angle = 0; angle < 360; angle += 15)
            {
                var direction = Quaternion.AngleAxis(angle, cabin.up) * cabin.forward;
                if (Physics.Raycast(cabin.position + direction * 20, -direction, out var hit, 20, LayerUtil.DefaultEquivalent) &&
                    FlightGlobals.GetPartUpwardsCached(hit.transform.gameObject)?.transform == cabin && Vector3.Dot(hit.normal, direction) > 0.95f)
                    yield return hit;
            }
        }

        private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);
    }
}
