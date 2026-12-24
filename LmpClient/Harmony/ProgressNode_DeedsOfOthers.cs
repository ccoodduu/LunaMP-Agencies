using HarmonyLib;
using KSPAchievements;
using LmpClient.Systems.Agency;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.ShareAchievements;
using LmpClient.Systems.VesselCoupleSys;
using LmpClient.Utilities;
using LmpCommon.Agency;
using LmpCommon.Enums;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// KSP pays for a milestone when any vessel in the game reaches it. The vessels of the other players are in our game too, so
    /// without this everybody who is in flight gets the money for what one player did.
    /// </summary>
    internal static class DeedsOfOthers
    {
        internal static bool Counts(Vessel vessel)
        {
            if (vessel == null || MainSystem.NetworkState < ClientState.Running) return true;

            var locks = LockSystem.LockQuery;
            var agencies = AgencySystem.Singleton;
            return !DeedPolicy.IsDeedOfAnother(locks.GetUpdateLockOwner(vessel.id) ?? locks.GetUnloadedUpdateLockOwner(vessel.id),
                SettingsSystem.CurrentSettings.PlayerName, agencies.GetVesselAgency(vessel.id), agencies.MyAgencyId);
        }

        internal static bool CountsMeeting(Vessel other)
        {
            if (!Counts(FlightGlobals.ActiveVessel)) return false;
            if (other == null || MainSystem.NetworkState < ClientState.Running) return true;

            var agencies = AgencySystem.Singleton;
            return !DeedPolicy.IsMeetingOfAnother(LockSystem.LockQuery.GetControlLockOwner(other.id), SettingsSystem.CurrentSettings.PlayerName,
                agencies.GetVesselAgency(other.id), agencies.MyAgencyId);
        }

        internal static IEnumerable<MethodBase> Handlers<T>(string name = null) => typeof(CelestialBodyOrbit).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(CelestialBodyOrbit).Namespace && typeof(ProgressNode).IsAssignableFrom(t))
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Where(m => (name == null || m.Name == name) && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(T));
    }

    [HarmonyPatch]
    public class ProgressNode_Situation
    {
        private static IEnumerable<MethodBase> TargetMethods() => DeedsOfOthers.Handlers<GameEvents.HostedFromToAction<Vessel, Vessel.Situations>>();

        [HarmonyPrefix]
        private static bool Prefix(GameEvents.HostedFromToAction<Vessel, Vessel.Situations> __0) => DeedsOfOthers.Counts(__0.host);
    }

    [HarmonyPatch]
    public class ProgressNode_SphereOfInfluence
    {
        private static IEnumerable<MethodBase> TargetMethods() => DeedsOfOthers.Handlers<GameEvents.HostedFromToAction<Vessel, CelestialBody>>();

        [HarmonyPrefix]
        private static bool Prefix(GameEvents.HostedFromToAction<Vessel, CelestialBody> __0) => DeedsOfOthers.Counts(__0.host);
    }

    /// <summary>
    /// Records of speed, altitude, depth and distance: a passenger flies the same vessel as the pilot. KSP asks for every vessel in every
    /// frame and then only counts the active one.
    /// </summary>
    [HarmonyPatch]
    public class ProgressNode_Records
    {
        private static IEnumerable<MethodBase> TargetMethods() => DeedsOfOthers.Handlers<Vessel>("iterateVessels");

        [HarmonyPrefix]
        private static bool Prefix(Vessel __0) => !ReferenceEquals(__0, FlightGlobals.ActiveVessel) || DeedsOfOthers.Counts(__0);
    }

    [HarmonyPatch(typeof(ProgressNode))]
    [HarmonyPatch("AwardProgressInterval")]
    public class ProgressNode_RecordStep
    {
        [HarmonyPostfix]
        private static void Postfix(ProgressNode __instance) => ShareAchievementsSystem.Singleton.RecordStepPaid(__instance);
    }

    /// <summary>
    /// KSP only looks whether the other vessel is in orbit. When one of two members still climbs to the other one, only the game of the
    /// one who climbs counts the meeting. So the member who leaves it to the other one looks again when it was not counted.
    /// </summary>
    [HarmonyPatch(typeof(Rendezvous))]
    [HarmonyPatch("OnVesselLoaded")]
    public class ProgressNode_Rendezvous
    {
        private const float SecondsForTheOther = 3;
        private static bool _late;

        [HarmonyPrefix]
        private static bool Prefix(Rendezvous __instance, Vessel __0)
        {
            if (_late || DeedsOfOthers.CountsMeeting(__0)) return true;

            CoroutineUtil.StartDelayedRoutine("LateRendezvous", () => CountLate(__instance, __0), SecondsForTheOther);
            return false;
        }

        private static void CountLate(Rendezvous milestone, Vessel other)
        {
            if (milestone.IsComplete || !other || !other.loaded || !FlightGlobals.ActiveVessel || !DeedsOfOthers.Counts(FlightGlobals.ActiveVessel)) return;

            _late = true;
            try
            {
                AccessTools.Method(typeof(Rendezvous), "OnVesselLoaded").Invoke(milestone, new object[] { other });
            }
            finally
            {
                _late = false;
            }
        }
    }

    [HarmonyPatch]
    public class ProgressNode_Docking
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[] { typeof(Docking), typeof(StationConstruction), typeof(BaseConstruction) }
            .Select(t => AccessTools.Method(t, t == typeof(Docking) ? "OnPartsCoupled" : "onPartsCoupled"));

        /// <summary>
        /// The game of the player who docked told us, and we repeat the docking.
        /// </summary>
        [HarmonyPrefix]
        private static bool Prefix() => !VesselCoupleSystem.Singleton.IgnoreEvents;
    }
}
