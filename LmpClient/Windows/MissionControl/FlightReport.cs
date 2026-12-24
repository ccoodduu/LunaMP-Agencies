using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselFlightPlanSys;
using LmpClient.Systems.VesselFlightStateSys;
using LmpClient.Systems.VesselPositionSys;
using LmpCommon.Maneuvers;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpClient.Windows.MissionControl
{
    /// <summary>
    /// What mission control knows about a flight at one moment. All of it comes from what every game receives about every vessel, so it is also
    /// there for a vessel that is not loaded.
    /// </summary>
    public class FlightReport
    {
        public class Resource
        {
            public string Name;
            public double Amount;
            public double Capacity;
        }

        public string Name;

        /// <summary>
        /// Null when nobody flies the vessel
        /// </summary>
        public string Pilot;

        public string Situation;
        public double MissionTime;
        public double Altitude;

        /// <summary>
        /// Null when it is not known
        /// </summary>
        public double? AboveGround;

        public double Speed;

        /// <summary>
        /// Against the stars, as KSP shows it high above a body, or against the ground
        /// </summary>
        public bool IsOrbitalSpeed;

        /// <summary>
        /// The two ends of the orbit and the seconds to them. Null on the ground, and the upper one for a vessel that leaves the body
        /// </summary>
        public double? Apoapsis;
        public double TimeToApoapsis;
        public double? Periapsis;
        public double TimeToPeriapsis;

        /// <summary>
        /// Null when nobody flies the vessel
        /// </summary>
        public float? Throttle;

        public int Stage;
        public PlannedManeuver? NextManeuver;
        public List<Resource> Resources;
        public List<string> Crew;

        public static FlightReport Of(Vessel vessel)
        {
            var body = vessel.mainBody;
            var orbit = vessel.orbit;
            var now = Planetarium.GetUniversalTime();
            var isOrbital = !vessel.LandedOrSplashed && vessel.altitude > body.navballSwitchRadiusMult * body.Radius;
            var pilot = LockSystem.LockQuery.GetControlLockOwner(vessel.id);
            var report = new FlightReport
            {
                Name = vessel.GetDisplayName(),
                Pilot = pilot,
                Situation = Vessel.GetSituationString(vessel),
                MissionTime = vessel.situation == Vessel.Situations.PRELAUNCH ? 0 : Math.Max(0, now - vessel.launchTime),
                Altitude = vessel.altitude,
                AboveGround = vessel.heightFromTerrain >= 0 ? vessel.heightFromTerrain : (double?)null,
                Speed = isOrbital ? orbit.getOrbitalVelocityAtUT(now).magnitude : SurfaceSpeed(vessel, pilot),
                IsOrbitalSpeed = isOrbital,
                Throttle = ThrottleOf(vessel, pilot),
                Stage = vessel.currentStage,
                NextManeuver = VesselFlightPlanSystem.Next(vessel),
                Resources = ResourcesOf(vessel),
                Crew = vessel.GetVesselCrew().Select(k => k.displayName.LocalizeRemoveGender()).ToList(),
            };
            if (vessel.LandedOrSplashed) return report;

            report.Periapsis = orbit.PeA;
            report.TimeToPeriapsis = orbit.timeToPe;
            if (orbit.eccentricity >= 1) return report;
            report.Apoapsis = orbit.ApA;
            report.TimeToApoapsis = orbit.timeToAp;
            return report;
        }

        /// <summary>
        /// KSP only calculates it for a loaded vessel. For the others it comes with the position.
        /// </summary>
        private static double SurfaceSpeed(Vessel vessel, string pilot)
        {
            if (vessel.loaded || string.IsNullOrEmpty(pilot)) return vessel.srfSpeed;
            return VesselPositionSystem.CurrentVesselUpdate.TryGetValue(vessel.id, out var position)
                ? position.Velocity.magnitude : 0;
        }

        private static float? ThrottleOf(Vessel vessel, string pilot)
        {
            if (string.IsNullOrEmpty(pilot)) return null;
            if (pilot == SettingsSystem.CurrentSettings.PlayerName) return vessel.ctrlState.mainThrottle;
            return VesselFlightStateSystem.LastThrottle.TryGetValue(vessel.id, out var throttle) ? throttle : (float?)null;
        }

        private static List<Resource> ResourcesOf(Vessel vessel)
        {
            var amounts = vessel.loaded
                ? vessel.parts.SelectMany(p => p.Resources).Select(r => new { r.info, r.amount, r.maxAmount })
                : vessel.protoVessel.protoPartSnapshots.SelectMany(p => p.resources).Select(r => new { info = r.definition, r.amount, r.maxAmount });
            return amounts.Where(r => r.info != null && r.info.isVisible && r.maxAmount > 0).GroupBy(r => r.info)
                .Select(g => new Resource { Name = g.Key.displayName.LocalizeRemoveGender(), Amount = g.Sum(r => r.amount), Capacity = g.Sum(r => r.maxAmount) })
                .OrderByDescending(r => r.Capacity).ToList();
        }
    }
}
