using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// follow &lt;kerbal&gt; &lt;vessel&gt; writes down for every frame from where this player looks, and where the kerbal is: in the vessel,
    /// outside, in both or in none. Places are relative to the vessel. A cut or a double is much shorter than the time between two commands.
    /// </summary>
    internal static class PassageRecorder
    {
        private static readonly List<object[]> Frames = new List<object[]>();
        private static string _kerbal;
        private static Guid _vessel;
        private static bool _started;

        public static object Follow(string[] args)
        {
            Frames.Clear();
            _vessel = new Guid(args.Last());
            _kerbal = string.Join(" ", args.Take(args.Length - 1).ToArray());
            if (!_started) TimingManager.LateUpdateAdd(TimingManager.TimingStage.BetterLateThanNever, Record);
            _started = true;
            return null;
        }

        /// <summary>
        /// For every frame: the time, the camera, from where and into which direction it looks, where the kerbal is, and its place there.
        /// </summary>
        public static object Followed()
        {
            _kerbal = null;
            return Frames;
        }

        private static void Record()
        {
            if (_kerbal == null || !HighLogic.LoadedSceneIsFlight || FlightGlobals.ActiveVessel == null) return;
            var vessel = FlightGlobals.Vessels.FirstOrDefault(v => v != null && v.id == _vessel);
            if (vessel == null || !vessel.loaded)
            {
                Frames.Add(new object[] { Time.realtimeSinceStartup, "no vessel", null, null, "none", null });
                return;
            }

            var inside = CameraManager.Instance.currentCameraMode == CameraManager.CameraMode.IVA;
            var eyes = inside ? InternalCamera.Instance.transform : FlightCamera.fetch.transform;
            var from = inside ? InternalSpace.InternalToWorld(eyes.position) : eyes.position;
            var towards = (inside ? InternalSpace.InternalToWorld(eyes.rotation) : eyes.rotation) * Vector3.forward;

            var body = vessel.GetVesselCrew().Find(k => k.name == _kerbal)?.KerbalRef;
            var eva = FlightGlobals.Vessels.FirstOrDefault(v => v != null && v.isEVA && v.loaded && v.gameObject.activeInHierarchy &&
                                                                v.GetVesselCrew().Any(k => k.name == _kerbal));
            var place = eva != null ? eva.transform.position : body != null ? InternalSpace.InternalToWorld(body.transform.position) : (Vector3?)null;
            Frames.Add(new object[]
            {
                Time.realtimeSinceStartup, CameraManager.Instance.currentCameraMode.ToString(), Numbers(vessel.transform.InverseTransformPoint(from)),
                Numbers(vessel.transform.InverseTransformDirection(towards)),
                body != null ? eva != null ? "both" : "inside" : eva != null ? "outside" : "none",
                place == null ? null : Numbers(vessel.transform.InverseTransformPoint(place.Value)),
            });
        }

        private static float[] Numbers(Vector3 vector) => new[] { vector.x, vector.y, vector.z };
    }
}
