using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using LmpClient;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselDecoupleSys;
using LmpClient.Systems.VesselPositionSys;
using LmpClient.Systems.VesselUndockSys;
using LmpCommon.Message.Data.Vessel;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// Two things that happen faster than a script can send commands, and other situations that a player rarely gets into.
    /// </summary>
    internal static class AtOnceCommands
    {
        /// <summary>
        /// A part of our vessel breaks off and is destroyed a moment later.
        /// </summary>
        public static object LosePart(string[] args)
        {
            var part = FlightGlobals.ActiveVessel.parts.First(p => p.partInfo.name.StartsWith(args[0]));
            part.decouple(0);
            var lost = part.vessel;
            MainSystem.Singleton.StartCoroutine(Later(3, () => lost.parts.ToList().ForEach(p => p.explode())));
            return lost.id;
        }

        /// <summary>
        /// Everything of our vessel below the parts with this name explodes in one frame, piece by piece as in a crash. Answers how many parts.
        /// </summary>
        public static object BreakUp(string[] args)
        {
            var parts = FlightGlobals.ActiveVessel.parts.Count;
            foreach (var part in FlightGlobals.ActiveVessel.parts.Where(p => p.partInfo.name.StartsWith(args[0])).ToList()) ExplodeDown(part);
            return parts - FlightGlobals.ActiveVessel.parts.Count;
        }

        private static void ExplodeDown(Part part)
        {
            var below = part.children.ToList();
            part.explode();
            below.ForEach(ExplodeDown);
        }

        /// <summary>
        /// A part of our vessel explodes, and KSP saves the game right after that, as it does now and then.
        /// </summary>
        public static object ExplodeAndSave(string[] args)
        {
            FlightGlobals.ActiveVessel.parts.First(p => p.partInfo.name.StartsWith(args[0])).explode();
            MainSystem.Singleton.StartCoroutine(Later(2, () => GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE)));
            return null;
        }

        /// <summary>
        /// Our kerbal leaves the seat and sits down again a moment later.
        /// </summary>
        public static object StandUpAndSitDown(string[] args)
        {
            var seat = FlightGlobals.VesselsLoaded.SelectMany(v => v.FindPartModulesImplementing<KerbalSeat>())
                .First(s => s.Occupant && s.Occupant.protoModuleCrew[0].name == args[0]);
            seat.Occupant.FindModuleImplementing<KerbalEVA>().OnDeboardSeat();
            MainSystem.Singleton.StartCoroutine(Later(5, seat.BoardSeat));
            return null;
        }

        private static IEnumerator Later(int frames, Action action)
        {
            for (var i = 0; i < frames; i++) yield return new WaitForFixedUpdate();
            action();
        }

        /// <summary>Which kerbal takes the next walk.</summary>
        public static object WalkAs(string[] args) => SettingsSystem.CurrentSettings.WalkingKerbal = args[0];

        /// <summary>
        /// Puts our kerbal 200 m above the Mun, where the ground is still to be built.
        /// </summary>
        public static object Mun(string[] args)
        {
            var mun = FlightGlobals.Bodies.First(b => b.name == "Mun");
            FlightGlobals.fetch.SetVesselPosition(mun.flightGlobalsIndex, 0, double.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture), 200, 0, 0, false);
            FlightGlobals.ActiveVessel.terrainAltitude = -1; // still that of the old place, and the kerbal would crash if it was higher there
            return null;
        }

        private static int _splitsLate, _unityThread;

        /// <summary>
        /// The threads of this game are busy, so a split that is handled in one of them comes so many seconds late.
        /// </summary>
        public static object LateSplits(string[] args)
        {
            _unityThread = System.Threading.Thread.CurrentThread.ManagedThreadId;
            return _splitsLate = (int)(1000 * float.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture));
        }

        [HarmonyPatch]
        private static class LateSplit
        {
            private static IEnumerable<MethodBase> TargetMethods() => new[]
            {
                AccessTools.Method(typeof(VesselUndockMessageHandler), "HandleMessage"),
                AccessTools.Method(typeof(VesselDecoupleMessageHandler), "HandleMessage")
            };

            private static void Prefix()
            {
                if (System.Threading.Thread.CurrentThread.ManagedThreadId != _unityThread) System.Threading.Thread.Sleep(_splitsLate);
            }
        }

        private static int _standStill;

        /// <summary>
        /// For so many positions this game says that its vessels stand still in space, as KSP sometimes does right after LMP loaded a vessel again.
        /// </summary>
        public static object StandStill(string[] args) => _standStill = int.Parse(args[0]);

        [HarmonyPatch(typeof(VesselPositionMessageSender), "CreateMessageFromVessel")]
        private static class StandingStill
        {
            private static void Postfix(VesselPositionMsgData __result, Vessel vessel)
            {
                if (_standStill <= 0 || __result == null) return;
                _standStill--;
                __result.Orbit[1] = 1 - 1e-16;
                __result.Orbit[2] = vessel.orbit.pos.magnitude / 2;
                __result.Orbit[5] = 3.14159262071702;
            }
        }

        private static bool _wrongName;
        public static object WrongWalker(string[] args) => _wrongName = bool.Parse(args[0]);

        /// <summary>
        /// The server refuses a kerbal that says it is somebody else. By reflection for plain LunaMultiplayer.
        /// </summary>
        [HarmonyPatch]
        private static class Refusal
        {
            private static MethodBase Method => AccessTools.Method(AccessTools.TypeByName("LmpClient.Systems.Agency.ToolingClient"), "BindWalker");
            private static bool Prepare() => AccessTools.TypeByName("LmpClient.Systems.Agency.ToolingClient") != null && Method != null;
            private static MethodBase TargetMethod() => Method;
            private static void Prefix(ref string name)
            {
                if (_wrongName) name = "Nobody Kerman";
            }
        }
    }
}
