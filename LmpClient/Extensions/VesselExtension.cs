using KSP.Localization;
using LmpClient.Events;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using System.Linq;
using UnityEngine;

namespace LmpClient.Extensions
{
    public static class VesselExtension
    {
        /// <summary>
        /// A craft that comes with KSP is called "#autoLOC_501248" until somebody renames it. The server, its website and Discord cannot
        /// translate that.
        /// </summary>
        public static string ReadableName(this Vessel vessel) => ReadableName(vessel.vesselName);

        public static string ReadableName(string name) => name != null && name.StartsWith("#autoLOC") ? Localizer.Format(name) : name;

        /// <summary>
        /// Returns true or false in case the vessel is an asteroid or a comet
        /// </summary>
        public static bool IsCometOrAsteroid(this Vessel vessel)
        {
            return IsComet(vessel) || IsAsteroid(vessel);
        }

        /// <summary>
        /// Returns true or false in case the vessel is a comet
        /// </summary>
        public static bool IsComet(this Vessel vessel)
        {
            if (vessel != null && !vessel.loaded)
                return vessel.protoVessel.IsCometOrAsteroid();

            //Check the vessel has exactly one part.
            return vessel && vessel.parts != null && vessel.parts.Count == 1 && vessel.parts[0].partName == "PotatoComet";
        }

        /// <summary>
        /// Returns true or false in case the vessel is an asteroid
        /// </summary>
        public static bool IsAsteroid(this Vessel vessel)
        {
            if (vessel != null && !vessel.loaded)
                return vessel.protoVessel.IsCometOrAsteroid();

            //Check the vessel has exactly one part.
            return vessel && vessel.parts != null && vessel.parts.Count == 1 && vessel.parts[0].partName == "PotatoRoid";
        }

        /// <summary>
        /// Advance the orbit epoch to the specified time sent as parameter
        /// </summary>
        public static void AdvanceShipPosition(this Vessel vessel, double time)
        {
            //If we advance the orbit when flying, we risk going inside the terrain as the orbit goes deep down the planet!
            if (vessel.situation <= Vessel.Situations.FLYING) return;

            var obtPos = vessel.orbit.getRelativePositionAtUT(time);
            var obtVel = vessel.orbit.getOrbitalVelocityAtUT(time);

            if (!vessel.packed)
                vessel.GoOnRails();

            vessel.orbit.UpdateFromStateVectors(obtPos, obtVel, vessel.mainBody, time);
            vessel.orbitDriver.updateFromParameters();

            OrbitPhysicsManager.CheckReferenceFrame();
            OrbitPhysicsManager.HoldVesselUnpack(10);
            vessel.IgnoreGForces(20);
        }

        /// <summary>
        /// Get vessel cost
        /// </summary>
        public static float GetShipCosts(this Vessel vessel, out float dryCost, out float fuelCost)
        {
            dryCost = 0f;
            fuelCost = 0f;

            foreach (var part in vessel.parts)
            {
                var partPrice = part.partInfo.cost + part.GetModuleCosts(part.partInfo.cost);
                var partResourcePrice = 0f;
                foreach (var resource in part.Resources)
                {
                    partPrice -= resource.info.unitCost * (float)resource.maxAmount;
                    partResourcePrice += resource.info.unitCost * (float)resource.amount;
                }

                dryCost += partPrice;
                fuelCost += partResourcePrice;
            }

            return dryCost + fuelCost;
        }

        /// <summary>
        /// Freeze a vessel position
        /// </summary>
        public static void FreezePosition(this Vessel vessel)
        {
            if (vessel != null && !vessel.packed && vessel.parts.Count > 0)
            {
                if (vessel.rootPart && vessel.rootPart.Rigidbody && vessel.rootPart.Rigidbody.constraints == RigidbodyConstraints.None)
                {
                    vessel.parts?.ForEach(p => p.Rigidbody.constraints = RigidbodyConstraints.FreezeAll);
                }
            }
        }

        /// <summary>
        /// Freeze a vessel position
        /// </summary>
        public static void UnfreezePosition(this Vessel vessel)
        {
            if (vessel != null && !vessel.packed && vessel.parts.Count > 0)
            {
                if (vessel.rootPart && vessel.rootPart.Rigidbody && vessel.rootPart.Rigidbody.constraints == RigidbodyConstraints.FreezeAll)
                {
                    vessel.parts?.ForEach(p => p.Rigidbody.constraints = RigidbodyConstraints.None);
                }
            }
        }


        /// <summary>
        /// Freeze a vessel position
        /// </summary>
        public static Part FindPart(this Vessel vessel, uint partFlightId)
        {
            if (vessel != null && !vessel.packed && vessel.parts.Count > 0)
            {
                for (var i = 0; i < vessel.parts.Count; i++)
                {
                    if (vessel.parts[i].flightID == partFlightId)
                        return vessel.parts[i];
                }
            }

            return null;
        }

        public static void RemoveAllCrew(this Vessel vessel)
        {
            foreach (var part in vessel.Parts)
            {
                foreach (var crew in part.protoModuleCrew)
                {
                    vessel.RemoveCrew(crew);
                }
            }

            //GetVesselCrew returns the list that RemoveCrew changes
            foreach (var crew in vessel.GetVesselCrew().ToArray())
            {
                vessel.RemoveCrew(crew);
            }

            vessel.DespawnCrew();

            // KSP would seat these bodies in the next vessel with the same crew, but they are gone at the end of the frame.
            foreach (var part in vessel.Parts)
                foreach (var crew in part.protoModuleCrew)
                    crew.KerbalRef = null;
        }

        public static bool IsImmortal(this Vessel vessel)
        {
            //Do not check against the locks as they generate garbage. Instead check if the vessel is immortal by looking at the crash tolerance first
            if (vessel.rootPart)
                return float.IsPositiveInfinity(vessel.rootPart.crashTolerance);

            if (!LockSystem.LockQuery.UpdateLockExists(vessel.id)) return false;

            return !LockSystem.LockQuery.UpdateLockBelongsToPlayer(vessel.id, SettingsSystem.CurrentSettings.PlayerName);
        }

        /// <summary>
        /// KSP turns on physics for a vessel that splits off. But the parts of a vessel that was loaded a moment ago are still on rails, and
        /// then KSP never lets them go: they hang in space while everything else falls. So the new vessel is on rails too, until KSP takes
        /// both off
        /// </summary>
        public static void StayOnRailsLike(this Vessel splitOff, Vessel original)
        {
            if (!original.packed || splitOff.packed) return;

            var body = original.mainBody;
            splitOff.precalc.CalculatePhysicsStats();
            splitOff.Landed = original.Landed;
            splitOff.Splashed = original.Splashed;
            if (splitOff.LandedOrSplashed)
            {
                body.GetLatLonAlt(splitOff.vesselTransform.position, out splitOff.latitude, out splitOff.longitude, out splitOff.altitude);
                splitOff.srfRelRotation = Quaternion.Inverse(body.bodyTransform.rotation) * splitOff.vesselTransform.rotation;
            }
            else
            {
                var time = Planetarium.GetUniversalTime();
                splitOff.orbit.UpdateFromStateVectors((splitOff.CoMD - body.position).xzy, original.orbit.getOrbitalVelocityAtUT(time), body, time);
            }
            splitOff.GoOnRails();
        }

        /// <summary>
        /// Set all vessel parts to unbreakable or not (makes the vessel immortal or not)
        /// </summary>
        public static void SetImmortal(this Vessel vessel, bool immortal)
        {
            if (vessel == null) return;

            //The root part is not enough: after a docking, half of the parts come from a vessel in the other state
            if (vessel.rootPart && vessel.Parts.All(p => !p || p.IsImmortal() == immortal)) return;

            var buoyancy = vessel.GetComponent<PartBuoyancy>();
            if (buoyancy)
            {
                buoyancy.enabled = !immortal;
            }

            var collisionEnhancer = vessel.GetComponent<CollisionEnhancer>();
            if (collisionEnhancer)
            {
                collisionEnhancer.enabled = !immortal;
            }

            var flightIntegrator = vessel.GetComponent<FlightIntegrator>();
            if (flightIntegrator)
            {
                flightIntegrator.enabled = !immortal;
            }

            if (vessel.loaded)
            {
                LunaLog.Log($"Making vessel {vessel.id} {(immortal ? "immortal" : "mortal")}");
                foreach (var part in vessel.Parts.Where(p => p && p.IsImmortal() != immortal))
                {
                    part.SetImmortal(immortal);
                }
            }

            if (immortal)
            {
                ImmortalEvent.onVesselImmortal.Fire(vessel);
            }
            else
            {
                ImmortalEvent.onVesselMortal.Fire(vessel);
            }
        }
    }
}
