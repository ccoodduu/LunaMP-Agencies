using HarmonyLib;
using LmpClient.Localization;
using LmpClient.Systems.Agency;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselPositionSys;
using LmpCommon.Agency;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace LmpClient.VesselUtilities
{
    /// <summary>
    /// Bases of Kerbal Konstructs that others have and this game does not. The ground of the base is missing here, so a craft that stands on
    /// it would fall as soon as this game moves it, and everybody would see that. So such a craft stays as its last pilot left it.
    /// </summary>
    public static class MissingBases
    {
        private const double Reach = 2500;
        private const double SameGround = 1.5;

        /// <summary>KSP puts vessels on the ground with this one. The public one leaves out details of the terrain.</summary>
        private static readonly Func<PQS, Vector3d, bool, double> SurfaceHeight = AccessTools.MethodDelegate<Func<PQS, Vector3d, bool, double>>(
            AccessTools.Method(typeof(PQS), "GetSurfaceHeight", new[] { typeof(Vector3d), typeof(bool) }));

        private static readonly HashSet<string> Told = new HashSet<string>();
        private static readonly HashSet<Vessel> LeftBesideUs = new HashSet<Vessel>();
        private static List<(string Name, string Body, double Latitude, double Longitude)> _installed;

        /// <summary>
        /// Whether this game must leave the vessel alone. Another player who has the base can still move it, and who flies it here already may go on.
        /// </summary>
        public static bool Holds(Vessel vessel)
        {
            if (!vessel || IsMoved(vessel.id)) return false;
            var name = Under(vessel);
            if (name == null) return false;
            if (Told.Add(name)) Tell(name);
            return true;
        }

        public static bool Holds(Guid vesselId) => Holds(FlightGlobals.FindVessel(vesselId));

        public static void Tell(string name) => LunaScreenMsg.PostScreenMessage(string.Format(KkLaunchSiteIntegration.IsInstalled
            ? LocalizationContainer.ScreenText.BaseIsMissing : LocalizationContainer.ScreenText.BaseNeedsMod, name), 10f, ScreenMessageStyle.UPPER_CENTER);

        /// <summary>The name of the missing base on whose ground a vessel stands, or null.</summary>
        public static string Under(Vessel vessel)
        {
            if (!vessel || vessel.situation != Vessel.Situations.LANDED && vessel.situation != Vessel.Situations.PRELAUNCH) return null;

            var name = (KkLaunchSiteIntegration.IsInstalled ? null : BaseNear(vessel)) ?? UnknownSite(vessel);
            return name != null && !StandsOnOurGround(vessel) ? name : null;
        }

        private static bool IsMoved(Guid vesselId) => LockSystem.LockQuery.ControlLockExists(vesselId) || IsMovedByOther(vesselId);

        private static bool IsMovedByOther(Guid vesselId) => LockSystem.LockQuery.UpdateLockExists(vesselId) &&
            !LockSystem.LockQuery.UpdateLockBelongsToPlayer(vesselId, SettingsSystem.CurrentSettings.PlayerName);

        /// <summary>The files of our own bases are in every game, but they do nothing without Kerbal Konstructs.</summary>
        private static string BaseNear(Vessel vessel)
        {
            if (_installed == null)
            {
                _installed = GameDatabase.Instance.GetConfigNodes("KK_GroupCenter")
                    .Where(n => n.HasValue("Group") && n.HasValue("CelestialBody") && n.HasValue("RefLatitude") && n.HasValue("RefLongitude"))
                    .Select(n => (n.GetValue("Group"), n.GetValue("CelestialBody"), Number(n.GetValue("RefLatitude")), Number(n.GetValue("RefLongitude")))).ToList();
            }

            var place = vessel.mainBody.GetRelSurfaceNVector(vessel.latitude, vessel.longitude) * vessel.mainBody.Radius;
            return _installed.Where(b => b.Body == vessel.mainBody.bodyName &&
                                         Vector3d.Distance(place, vessel.mainBody.GetRelSurfaceNVector(b.Latitude, b.Longitude) * vessel.mainBody.Radius) < Reach)
                .Select(b => b.Name).FirstOrDefault();
        }

        private static string UnknownSite(Vessel vessel)
        {
            var site = vessel.launchedFrom;
            if (string.IsNullOrEmpty(site) || vessel.landedAt != site || !PSystemSetup.Instance) return null;
            return PSystemSetup.Instance.IsFacilityOrLaunchSite(site, out _, out _) ? null : AgencyLaunchSitePolicy.BaseOf(site);
        }

        private static bool StandsOnOurGround(Vessel vessel)
        {
            if (vessel.protoVessel == null || !vessel.mainBody.pqsController) return true;
            var ground = GroundHere(vessel);
            //When KSP loads a vessel that is below the ground of this game, it lifts the middle of it up to there
            var altitude = Math.Abs(vessel.altitude - ground) < 0.01 ? vessel.protoVessel.altitude : vessel.altitude;
            return Math.Abs(altitude - vessel.heightFromTerrain - ground) < SameGround;
        }

        private static double GroundHere(Vessel vessel) =>
            SurfaceHeight(vessel.mainBody.pqsController, vessel.mainBody.GetRelSurfaceNVector(vessel.latitude, vessel.longitude), true) - vessel.mainBody.Radius;

        /// <summary>
        /// The other way round: a player without the base left a craft there on the bare ground, which is higher or lower than the base. KSP can put it
        /// on the ground of this game, but it only does that when the detail of the terrain differs.
        /// </summary>
        /// <returns>
        /// Whether physics may start for the vessel. Until it is ours LMP puts it back again and again to where its pilot left it, which is in the ground here.
        /// </returns>
        public static bool PutOnBase(Vessel vessel)
        {
            if (WasLeftBesideUs(vessel)) return false;
            //On a launch site KSP does it anyway
            if (!vessel.loaded || vessel.situation != Vessel.Situations.LANDED || !MayStandElsewhere(vessel)) return true;

            var stoodOn = FlightGlobals.getAltitudeAtPos((Vector3d)vessel.vesselTransform.position, vessel.mainBody) - vessel.heightFromTerrain;
            var isAbove = FindGroundBelow(vessel, out var distance) && distance - vessel.heightFromTerrain > SameGround;
            if (!isAbove && stoodOn > GroundHere(vessel) - 0.3) return true;

            if (!LockSystem.LockQuery.UpdateLockBelongsToPlayer(vessel.id, SettingsSystem.CurrentSettings.PlayerName) ||
                VesselPositionSystem.Singleton.VesselHavePositionUpdatesQueued(vessel.id)) return false;

            vessel.PQSminLevel = 0;
            vessel.skipGroundPositioning = false;
            //KSP takes the way up out of the ground for a fall through it, and the parts explode
            foreach (var part in vessel.parts.Where(p => p.collisionEnhancer)) part.collisionEnhancer.framesToSkip = 10;
            return true;
        }

        /// <summary>
        /// Call this when a vessel becomes ours. When the player without the base leaves while we are near, physics runs here already, and the craft
        /// would fall through the ground. Putting it on the ground now throws it into the air sometimes, so it stays where it is until KSP loads it again.
        /// </summary>
        public static void TakeOver(Vessel vessel)
        {
            if (!vessel.loaded || vessel.packed || vessel.protoVessel == null || vessel.situation != Vessel.Situations.LANDED && vessel.situation != Vessel.Situations.PRELAUNCH) return;

            var height = vessel.protoVessel.height;
            if (height < 0 || !MayStandElsewhere(vessel) || FindGroundBelow(vessel, out var distance) && Math.Abs(distance - height) < SameGround) return;

            LunaLog.Log($"[LMP]: {vessel.vesselName} was left where the ground of this game is higher or lower. It stays like that until it is loaded again");
            LeftBesideUs.RemoveWhere(v => !v);
            LeftBesideUs.Add(vessel);
            vessel.GoOnRails();
            vessel.heightFromTerrain = height; //KSP looked for the ground below the craft, and it is above
        }

        public static bool WasLeftBesideUs(Vessel vessel) => LeftBesideUs.Contains(vessel) && !IsMovedByOther(vessel.id);

        private static bool MayStandElsewhere(Vessel vessel) =>
            KkLaunchSiteIntegration.IsInstalled && vessel.mainBody.pqsController && !IsMovedByOther(vessel.id) && BaseNear(vessel) != null;

        private static bool FindGroundBelow(Vessel vessel, out float distance)
        {
            const int scenery = 1 << 15;
            var found = Physics.Raycast(vessel.vesselTransform.position, -(Vector3)vessel.upAxis, out var ground, 600, scenery);
            distance = ground.distance;
            return found;
        }

        private static double Number(string text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : double.NaN;
    }
}
