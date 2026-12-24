using HarmonyLib;
using System;
using System.Linq;
using UnityEngine;

namespace LmpTestHarness
{
    internal static class CrewWatch
    {
        private static bool Wanted(Vessel v) => v && v.vesselName != null && v.vesselName.StartsWith("Rover of");

        internal static string Show(Vessel v) => $"parts={v.parts.Count} real=[{string.Join(", ", v.parts.Where(p => p.protoModuleCrew.Count > 0).Select(p => $"{p.partInfo.name}/{p.flightID}: {string.Join("+", p.protoModuleCrew.Select(k => k?.name))}"))}] " +
            $"cached=[{string.Join(", ", ((System.Collections.Generic.List<ProtoCrewMember>)AccessTools.Field(typeof(Vessel), "crew").GetValue(v)).Select(k => k?.name))}] for {AccessTools.Field(typeof(Vessel), "crewCachedPartCount").GetValue(v)}";

        private static void Say(string what, Vessel v) => Debug.Log($"[CREW] f={Time.frameCount} {what} {v.GetInstanceID()} {Show(v)}\n{Environment.StackTrace}");

        [HarmonyPatch(typeof(Vessel), nameof(Vessel.RebuildCrewList))]
        private static class Rebuild
        {
            private static void Postfix(Vessel __instance) { if (__instance.loaded && Wanted(__instance)) Say("rebuilt", __instance); }
        }

        [HarmonyPatch(typeof(Part), nameof(Part.RemoveCrewmember))]
        private static class Remove
        {
            private static void Postfix(Part __instance, ProtoCrewMember crew) { if (Wanted(__instance.vessel)) Say("out " + crew?.name, __instance.vessel); }
        }
    }
}
