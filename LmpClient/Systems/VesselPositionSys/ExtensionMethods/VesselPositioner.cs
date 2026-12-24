using LmpClient.Systems.TimeSync;
using LmpCommon;
using System.Diagnostics.CodeAnalysis;
using UnityEngine;

namespace LmpClient.Systems.VesselPositionSys.ExtensionMethods
{
    public static class VesselPositioner
    {
        public static void SetVesselPosition(this Vessel vessel, VesselPositionUpdate update, VesselPositionUpdate target, float percentage)
        {
            if (vessel == null || update == null || target == null) return;

            var lerpedBody = percentage < 0.5 ? update.Body : target.Body;

            ApplyOrbitInterpolation(vessel, update, target, lerpedBody, percentage);

            //Do not use CoM. It's not needed and it generate issues when you patch the protovessel with it as it generate weird commnet lines
            //It's important to set the static pressure as otherwise the vessel situation is not updated correctly when
            //Vessel.updateSituation() is called in the Vessel.LateUpdate(). Same applies for landed and splashed
            vessel.staticPressurekPa = FlightGlobals.getStaticPressure(target.LatLonAlt[2], lerpedBody);
            vessel.heightFromTerrain = target.HeightFromTerrain;

            ApplyInterpolationsToVessel(vessel, update, target, lerpedBody, percentage);

            vessel.protoVessel.UpdatePositionValues(vessel);
        }

        private static void ApplyOrbitInterpolation(Vessel vessel, VesselPositionUpdate update, VesselPositionUpdate target, CelestialBody lerpedBody, float percentage)
        {
            var currentPos = update.KspOrbit.getRelativePositionAtUT(TimeSyncSystem.UniversalTime);
            var targetPos = target.KspOrbit.getRelativePositionAtUT(TimeSyncSystem.UniversalTime);

            var currentVel = update.KspOrbit.getOrbitalVelocityAtUT(TimeSyncSystem.UniversalTime);
            var targetVel = target.KspOrbit.getOrbitalVelocityAtUT(TimeSyncSystem.UniversalTime);

            var lerpedPos = Vector3d.Lerp(currentPos, targetPos, percentage);
            var lerpedVel = Vector3d.Lerp(currentVel, targetVel, percentage);

            //This call will update the orbit PARAMETERS (ecc, sma, inc, etc) based on the vectors you pass as parameters
            //Bear in mind that this method will NOT reposition the vessel!!
            vessel.orbit.UpdateFromStateVectors(lerpedPos, lerpedVel, lerpedBody, TimeSyncSystem.UniversalTime);

            //Right after LMP loaded a vessel again its player's game says that it stands still in space. That is an eccentricity of nearly 1, and
            //when KSP rounds it up the vessel is nowhere. For a player who sits in it the game would hang. With a bit of speed KSP is right
            if (!(System.Math.Abs(vessel.orbit.eccentricity - 1) > 1e-9))
                vessel.orbit.UpdateFromStateVectors(lerpedPos, lerpedVel + Vector3d.one, lerpedBody, TimeSyncSystem.UniversalTime);
        }

        private static void ApplyInterpolationsToVessel(Vessel vessel, VesselPositionUpdate update, VesselPositionUpdate target, CelestialBody lerpedBody, float percentage)
        {
            var currentSurfaceRelRotation = Quaternion.Slerp(update.SurfaceRelRotation, target.SurfaceRelRotation, percentage);

            //If you don't set srfRelRotation and vessel is packed it won't change it's rotation
            vessel.srfRelRotation = currentSurfaceRelRotation;

            vessel.Landed = percentage < 0.5 ? update.Landed : target.Landed;
            vessel.Splashed = percentage < 0.5 ? update.Splashed : target.Splashed;

            vessel.latitude = LunaMath.Lerp(update.LatLonAlt[0], target.LatLonAlt[0], percentage);
            vessel.longitude = LunaMath.Lerp(update.LatLonAlt[1], target.LatLonAlt[1], percentage);
            vessel.altitude = LunaMath.Lerp(update.LatLonAlt[2], target.LatLonAlt[2], percentage);

            var rotation = (Quaternion)lerpedBody.rotation * currentSurfaceRelRotation;
            //Our own center of mass can still be that before a docking or a split, and then the vessel would be meters away
            var centerOfMass = Vector3.Lerp(update.LocalCoM, target.LocalCoM, percentage);
            if (float.IsNaN(centerOfMass.x)) centerOfMass = vessel.localCoM;
            SetVesselPositionAndRotation(vessel, GetPosition(vessel, update, lerpedBody, rotation, centerOfMass), rotation);
        }

        /// <summary>
        /// In the air a vessel is where its owner said it was at the moment that we show, and in space where its orbit has it at our time. When
        /// our clock is behind these are kilometers apart, so the change takes a second. KSP does not know the situation of a vessel that just
        /// split off, so it would come flying from there.
        /// </summary>
        private static Vector3d GetPosition(Vessel vessel, VesselPositionUpdate update, CelestialBody body, Quaternion rotation, Vector3 centerOfMass)
        {
            var inSpace = !vessel.Landed && !vessel.Splashed && (body.atmosphere ? vessel.altitude > body.atmosphereDepth : IsFarAboveGround(vessel));
            var goal = inSpace ? 1 : 0;
            update.OrbitShare = float.IsNaN(update.OrbitShare) ? goal : Mathf.MoveTowards(update.OrbitShare, goal, Time.fixedDeltaTime);

            var toldPosition = update.OrbitShare < 1 ? body.GetWorldSurfacePosition(vessel.latitude, vessel.longitude, vessel.altitude) : Vector3d.zero;
            if (update.OrbitShare <= 0) return toldPosition;

            var orbitPosition = vessel.orbit.getPositionAtUT(TimeSyncSystem.UniversalTime) - rotation * centerOfMass; //The orbit is that of the center of mass
            return update.OrbitShare >= 1 ? orbitPosition : Vector3d.Lerp(toldPosition, orbitPosition, Mathf.SmoothStep(0, 1, update.OrbitShare));
        }

        /// <summary>
        /// Where there is no air, a kerbal is off the ground at every step. KSP says -1 when it finds no ground below.
        /// </summary>
        private static bool IsFarAboveGround(Vessel vessel) => vessel.heightFromTerrain < 0 || vessel.heightFromTerrain > 500;

        /// <summary>
        /// Here we set the position and the rotation of every part at once, this is much more optimized than calling SetRotation and SetPosition
        /// </summary>
        [SuppressMessage("ReSharper", "ForCanBeConvertedToForeach")]
        private static void SetVesselPositionAndRotation(Vessel vessel, Vector3d position, Quaternion rotation)
        {
            if (!vessel.loaded)
            {
                vessel.vesselTransform.position = position;
                vessel.vesselTransform.rotation = rotation;
            }
            else
            {
                var parts = vessel.parts;
                var packed = vessel.packed;
                var speed = new PartSpeed(vessel);
                for (var i = 0; i < parts.Count; i++)
                {
                    var part = parts[i];
                    var partTransform = part.partTransform;
                    var partRotation = rotation * part.orgRot;
                    var isPhysical = part.physicalSignificance == Part.PhysicalSignificance.FULL;

                    // Use the interpolated rotation for part offsets — vessel.vesselTransform.rotation
                    // is stale (previous frame) and causes rotational position lag on large vessels
                    var partPosition = (Vector3)(position + rotation * part.orgPos);
                    if (packed || isPhysical)
                        partTransform.SetPositionAndRotation(partPosition, partRotation);
                    else
                    {
                        partTransform.rotation = partRotation;
                        partPosition = partTransform.position;
                    }

                    // For unpacked parts with rigidbodies, sync rb directly so the physics engine
                    // doesn't fight LMP's positioning on the next step (setting only transform.position
                    // on a non-kinematic Rigidbody causes visible oscillation as physics snaps it back)
                    var body = part.rb;
                    var hasBody = (bool)body;
                    if (!packed && hasBody)
                    {
                        body.rotation = partRotation;
                        if (isPhysical)
                            body.position = partPosition;
                    }

                    //We always need to set the part velocity (and it's rigidbody velocity)! Otherwise during dockings it won't be possible to dock
                    speed.Apply(part, hasBody ? body : null, partPosition);
                }
            }
        }

        /// <summary>
        /// Does the same as <see cref="Part.ResumeVelocity"/>, but calculates only once what is the same for all parts of a vessel.
        /// </summary>
        private readonly struct PartSpeed
        {
            private readonly bool _stands;
            private readonly Vector3d _ofVessel;
            private readonly CelestialBody _rotates;

            public PartSpeed(Vessel vessel)
            {
                _stands = vessel.LandedOrSplashed;
                _ofVessel = _stands ? Vector3d.zero : vessel.orbit.GetVel() - Krakensbane.GetFrameVelocity();
                _rotates = !_stands && vessel.orbit.referenceBody.inverseRotation ? vessel.orbit.referenceBody : null;
            }

            public void Apply(Part part, Rigidbody body, Vector3 position)
            {
                part.vel = _stands ? Vector3.zero : (Vector3)(ReferenceEquals(_rotates, null) ? _ofVessel : _ofVessel - _rotates.getRFrmVel(position));
                if (part.State == PartStates.DEAD) return;
                if (!ReferenceEquals(body, null)) body.velocity = part.vel;
                if (part.servoRb) part.servoRb.velocity = part.vel;
            }
        }
    }
}
