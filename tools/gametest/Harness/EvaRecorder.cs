using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// What the kerbals on EVA show, and the order in which it changed. Many movements are shorter than the time between two
    /// commands from gametest.py. With the clock of the computer: LMP sets the clock of a game, up to 3.5 s at once.
    /// </summary>
    internal static class EvaRecorder
    {
        private const int ArmsLayer = 1;

        public static readonly Dictionary<string, List<object[]>> Changes = new Dictionary<string, List<object[]>>();
        private static readonly Dictionary<string, string> Last = new Dictionary<string, string>();

        public static void Clear()
        {
            Changes.Clear();
            Last.Clear();
        }

        public static void Record()
        {
            if (!HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready) return;
            foreach (var vessel in FlightGlobals.VesselsLoaded.Where(v => v && v.isEVA))
            {
                var eva = vessel.FindPartModuleImplementing<KerbalEVA>();
                var animation = eva ? eva.GetComponent<Animation>() : null;
                if (!animation) continue;

                // Nothing is ever visible without graphics, and then Unity does not advance an animation.
                animation.cullingType = AnimationCullingType.AlwaysAnimate;

                var id = vessel.id.ToString();
                Remember(id, MainClip(animation));
                Remember(id + " pose", Pose(eva));
                Remember(id + " arms", Playing(animation).Where(s => s.layer == ArmsLayer).Select(s => s.name).FirstOrDefault());
            }
        }

        // Once: it looks through every class of every mod, and in every frame that made the game six times slower
        private static readonly Type EvaSystem = AccessTools.TypeByName("LmpClient.Systems.VesselEvaSys.VesselEvaSystem");

        /// <summary>
        /// The pose that the owner sent last, or that we show for another player's kerbal. An animation fades in at the speed of the
        /// game, so on a slow machine it says too late when a pose began. By reflection for plain LunaMultiplayer.
        /// </summary>
        private static string Pose(KerbalEVA eva)
        {
            var remote = eva.GetComponent("RemoteKerbal") as MonoBehaviour;
            if (remote && remote.enabled) return Look(remote, "_shown");

            var own = EvaSystem == null ? null : (IDictionary)AccessTools.Field(EvaSystem, "_own").GetValue(AccessTools.Property(EvaSystem, "Singleton").GetValue(null, null));
            return own != null && own.Contains(eva.vessel.id) ? Look(own[eva.vessel.id], "_sent") : null;
        }

        private static string Look(object of, string field)
        {
            var look = AccessTools.Field(of.GetType(), field).GetValue(of);
            return look == null ? null : AccessTools.Field(look.GetType(), "Pose").GetValue(look).ToString();
        }

        private static void Remember(string what, string clip)
        {
            if (clip == null || Last.TryGetValue(what, out var last) && last == clip) return;
            Last[what] = clip;
            if (!Changes.TryGetValue(what, out var changes)) Changes[what] = changes = new List<object[]>();
            changes.Add(new object[] { Math.Round(MotionRecorder.Now, 2), clip });
        }

        public static object Describe(KerbalEVA eva)
        {
            var animation = eva.GetComponent<Animation>();
            // By name: the harness also runs with plain LunaMultiplayer, which does not have it.
            var remote = eva.GetComponent("RemoteKerbal") as MonoBehaviour;
            return new Dictionary<string, object>
            {
                ["state"] = eva.fsm?.currentStateName,
                ["remote"] = remote && remote.enabled,
                ["clip"] = MainClip(animation),
                ["playing"] = Playing(animation).GroupBy(s => s.name).ToDictionary(s => s.Key, s => Math.Round(s.Max(copy => copy.weight), 2)),
                ["jetpack"] = eva.JetpackDeployed,
                ["thrusters"] = eva.part.fxGroups.Where(g => g.Active).Select(g => g.name).OrderBy(n => n).ToList(),
                ["lamp"] = eva.headLamp.activeSelf,
                ["helmet"] = eva.helmetTransform && eva.helmetTransform.gameObject.activeSelf,
                ["neckRing"] = eva.neckRingTransform && eva.neckRingTransform.gameObject.activeSelf,
                ["visor"] = eva.VisorState.ToString(),
                ["chute"] = eva.GetComponent<ModuleEvaChute>()?.deploymentState.ToString(),
                ["ragdoll"] = eva.isRagdoll,
            };
        }

        private static IEnumerable<AnimationState> Playing(Animation animation) =>
            animation.Cast<AnimationState>().Where(s => s.enabled && s.weight > 0.01f);

        /// <summary>
        /// The animation that is seen: a movement such as a landing plays on a higher layer over the walk. A queued clip has a
        /// suffix in its name.
        /// </summary>
        private static string MainClip(Animation animation) => Playing(animation)
            .Where(s => s.layer != ArmsLayer && s.weight > 0.5f)
            .OrderByDescending(s => s.layer).ThenByDescending(s => s.weight)
            .Select(s => s.name.Split(new[] { " - Queued" }, StringSplitOptions.None)[0]).FirstOrDefault();
    }
}
