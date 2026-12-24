using LmpCommon.Aboard;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.Aboard
{
    /// <summary>
    /// The body of another player's kerbal while it is out of its seat. KSP has no walking animation for the kerbals in a cabin,
    /// but they have the same bones as the kerbals on EVA.
    /// </summary>
    public class KerbalBody
    {
        private const float EvaWalkSpeed = 0.8f;
        private const float LongestStep = 0.3f;

        private readonly Kerbal _kerbal;
        private readonly Transform[] _bones;
        private readonly Vector3[] _bonePositions;
        private readonly Quaternion[] _boneRotations;
        private readonly Animation _evaAnimations;

        private Transform _interior;
        private Vector3 _fromPosition, _toPosition;
        private Quaternion _fromRotation, _toRotation;
        private float _reportedAt, _duration;
        private float _clipTime;

        public KerbalBody(Kerbal kerbal)
        {
            _kerbal = kerbal;
            _bones = kerbal.transform.Find("globalMove01")?.GetComponentsInChildren<Transform>(true) ?? new Transform[0];
            _bonePositions = _bones.Select(b => b.localPosition).ToArray();
            _boneRotations = _bones.Select(b => b.localRotation).ToArray();
            _evaAnimations = PartLoader.getPartInfoByName(kerbal.protoCrewMember.GetKerbalEVAPartName())?.partPrefab?.GetComponent<Animation>();
        }

        public bool Exists => _kerbal != null;

        public void Show(Part part, PlayerAboard player)
        {
            var transform = _kerbal.transform;
            var interior = part.internalModel.transform;
            var isFirst = _interior == null;
            if (_interior != interior || transform.parent != interior)
            {
                transform.SetParent(interior, true);
                _interior = interior;
                _reportedAt = 0;
                var shown = part.internalModel.GetComponentInChildren<MeshRenderer>()?.enabled ?? true;
                foreach (var renderer in _kerbal.GetComponentsInChildren<Renderer>()) renderer.enabled = shown;
            }

            if (_reportedAt != player.ReceivedAt)
            {
                _duration = Mathf.Clamp(player.ReceivedAt - _reportedAt, Time.deltaTime, LongestStep);
                _reportedAt = player.ReceivedAt;
                _fromPosition = transform.localPosition;
                _fromRotation = transform.localRotation;
                _toPosition = player.Position;
                _toRotation = player.Rotation;
                if (isFirst && player.CameOnFoot)
                {
                    _fromPosition = _toPosition;
                    _fromRotation = _toRotation;
                }
            }

            var progress = Mathf.Clamp01((Time.realtimeSinceStartup - _reportedAt) / _duration);
            transform.localPosition = Vector3.Lerp(_fromPosition, _toPosition, progress);
            transform.localRotation = Quaternion.Slerp(_fromRotation, _toRotation, progress);
            var speed = progress < 1 ? Vector3.Distance(_fromPosition, _toPosition) / _duration : 0;
            Animate(player.Posture, speed);
        }

        public void BackToSeat()
        {
            for (var i = 0; i < _bones.Length; i++)
            {
                if (_bones[i] == null) continue;
                _bones[i].localPosition = _bonePositions[i];
                _bones[i].localRotation = _boneRotations[i];
            }

            var seat = _kerbal.protoCrewMember.seat;
            if (seat != null) CrewSeats.PutInSeat(_kerbal, seat);
        }

        private void Animate(AboardPosture posture, float speed)
        {
            if (_evaAnimations == null) return;

            var walking = posture == AboardPosture.Walking && speed > 0.1f;
            var clip = _evaAnimations.GetClip(posture == AboardPosture.Floating ? "suspended" : walking ? "wkC_forward" : "idle");
            if (clip == null) return;
            _clipTime += Time.deltaTime * (walking ? speed / EvaWalkSpeed : 1);
            clip.SampleAnimation(_kerbal.gameObject, _clipTime % clip.length);
        }
    }
}
