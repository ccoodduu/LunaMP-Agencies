using UnityEngine;

namespace LmpFreeIva
{
    /// <summary>
    /// Moves the picture between KSP's camera outside and a place at a part, for example the eyes of a kerbal in a hatch. KSP's camera
    /// keeps its own place, so it does not notice, and the player can turn it on the way.
    /// </summary>
    internal static class CameraPath
    {
        private static Part _part;
        private static Vector3 _position;
        private static Quaternion _rotation;

        /// <summary>
        /// 0 at KSP's camera, 1 at the part
        /// </summary>
        private static float _progress, _goal, _seconds;

        private static bool _isMoved;
        private static Vector3 _ownPosition;
        private static Quaternion _ownRotation;

        public static bool IsActive => _part != null;

        public static bool IsThere => _progress == _goal;

        public static void Setup()
        {
            TimingManager.UpdateAdd(TimingManager.TimingStage.ObscenelyEarly, PutBack);
            TimingManager.LateUpdateAdd(TimingManager.TimingStage.BetterLateThanNever, Move);
        }

        public static void Begin(Part part, Vector3 position, Quaternion rotation, bool atThePart)
        {
            _part = part;
            _position = part.transform.InverseTransformPoint(position);
            _rotation = Quaternion.Inverse(part.transform.rotation) * rotation;
            _progress = _goal = atThePart ? 1 : 0;
        }

        public static void ToThePart(float seconds) => Go(1, seconds);

        public static void ToTheCamera(float seconds) => Go(0, seconds);

        private static void Go(float goal, float seconds)
        {
            _goal = goal;
            _seconds = seconds;
        }

        private static void PutBack()
        {
            if (!_isMoved) return;
            _isMoved = false;
            if (FlightCamera.fetch == null) return;
            FlightCamera.fetch.transform.localPosition = _ownPosition;
            FlightCamera.fetch.transform.localRotation = _ownRotation;
        }

        private static void Move()
        {
            if (_part == null) return;
            if (!HighLogic.LoadedSceneIsFlight || CameraManager.Instance.currentCameraMode != CameraManager.CameraMode.Flight)
            {
                _part = null;
                return;
            }

            if (_progress != _goal) _progress = Mathf.MoveTowards(_progress, _goal, Time.unscaledDeltaTime / _seconds);
            if (_progress == 0)
            {
                if (_goal == 0) _part = null;
                return;
            }

            var camera = FlightCamera.fetch.transform;
            _ownPosition = camera.localPosition;
            _ownRotation = camera.localRotation;
            _isMoved = true;
            var share = Mathf.SmoothStep(0, 1, _progress);
            camera.position = Vector3.Lerp(camera.position, _part.transform.TransformPoint(_position), share);
            camera.rotation = Quaternion.Slerp(camera.rotation, _part.transform.rotation * _rotation, share);

            // KSP has moved the planets and the stars after its own camera already.
            var sky = ScaledCamera.Instance;
            if (sky == null || sky.tgtRef == null) return;
            sky.transform.position = ScaledSpace.LocalToScaledSpace(sky.tgtRef.position);
            sky.transform.localRotation = sky.tgtRef.rotation;
        }
    }
}
