using LmpClient.Systems.Aboard;
using LmpClient.Systems.Agency;
using LmpClient.Systems.Lock;
using LmpClient.VesselUtilities;
using LmpCommon.Voice;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.Voice
{
    /// <summary>
    /// Finds out from where this player hears another one. The rules are in <see cref="VoiceRules"/>.
    /// </summary>
    internal static class VoicePlaces
    {
        private static readonly HashSet<string> Together = new HashSet<string>();

        public static VoicePlace Of(string player)
        {
            if (TryGetOffset(player, out var offset, out var sameVessel) &&
                VoiceRules.AreTogether(sameVessel, offset.magnitude, Together.Contains(player)))
            {
                Together.Add(player);
                return VoiceRules.Together(offset.magnitude, Vector3.Dot(offset, ToTheRight));
            }

            Together.Remove(player);
            return VoicePlace.OnRadio;
        }

        /// <summary>
        /// The way from the own kerbal to the one of the player, when both are on foot or both aboard our vessel
        /// </summary>
        private static bool TryGetOffset(string player, out Vector3 offset, out bool sameVessel)
        {
            offset = Vector3.zero;
            sameVessel = false;
            var vessel = HighLogic.LoadedSceneIsFlight && FlightGlobals.ready ? FlightGlobals.ActiveVessel : null;
            if (vessel == null || !vessel.loaded) return false;

            if (vessel.isEVA)
            {
                var other = VesselCommon.IsSpectating ? null : OnFoot(player);
                if (other == null) return false;
                offset = other.transform.position - vessel.transform.position;
                return true;
            }

            sameVessel = true;
            var aboard = AboardSystem.Singleton;
            if (!aboard.Others.TryGetValue(player, out var there) || there.VesselId != vessel.id) return false;
            if (!TryGetBody(vessel, aboard.OwnKerbal, out var own) || !TryGetBody(vessel, there.KerbalName, out var body)) return false;
            offset = body - (IsInside ? InternalSpace.InternalToWorld(InternalCamera.Instance.transform.position) : own);
            return true;
        }

        private static Vessel OnFoot(string player) => FlightGlobals.VesselsLoaded.FirstOrDefault(v =>
            v != null && v.isEVA && LockSystem.LockQuery.GetControlLockOwner(v.id) == player && VisibilityClient.CanSee(v));

        private static bool TryGetBody(Vessel vessel, string kerbal, out Vector3 position)
        {
            position = Vector3.zero;
            if (string.IsNullOrEmpty(kerbal)) return false;
            foreach (var part in vessel.parts)
            {
                foreach (var member in part.protoModuleCrew)
                {
                    if (member == null || member.name != kerbal) continue;
                    // KSP makes the interior when the player first looks inside. Until then the kerbal is where its part is.
                    var hasBody = member.KerbalRef != null && part.internalModel != null && InternalSpace.Instance != null;
                    position = hasBody ? InternalSpace.InternalToWorld(member.KerbalRef.transform.position) : part.transform.position;
                    return true;
                }
            }

            return false;
        }

        private static bool IsInside => InternalCamera.Instance != null && CameraManager.Instance != null &&
            (CameraManager.Instance.currentCameraMode == CameraManager.CameraMode.IVA ||
             CameraManager.Instance.currentCameraMode == CameraManager.CameraMode.Internal);

        private static Vector3 ToTheRight => IsInside
            ? InternalSpace.InternalToWorld(InternalCamera.Instance.transform.rotation) * Vector3.right
            : FlightCamera.fetch != null && FlightCamera.fetch.mainCamera != null ? FlightCamera.fetch.mainCamera.transform.right : Vector3.zero;
    }
}
