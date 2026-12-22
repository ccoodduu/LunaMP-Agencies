using HarmonyLib;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace LmpClient.Systems.VesselEvaSys
{
    /// <summary>
    /// Members of <see cref="KerbalEVA"/> that KSP keeps to itself.
    /// </summary>
    internal static class KerbalInternals
    {
        internal static readonly AccessTools.FieldRef<KerbalEVA, Vector3> WantedDirection = Field<Vector3>("tgtRpos");
        internal static readonly AccessTools.FieldRef<KerbalEVA, float> HeadingError = Field<float>("deltaHdg");
        internal static readonly AccessTools.FieldRef<KerbalEVA, Vector3> JetpackPush = Field<Vector3>("packLinear");
        internal static readonly AccessTools.FieldRef<KerbalEVA, int> RandomIdle = Field<int>("idleAnimationsIndex");
        internal static readonly AccessTools.FieldRef<KerbalEVA, bool> HelmetOn = Field<bool>("isHelmetEnabled");
        internal static readonly AccessTools.FieldRef<KerbalEVA, bool> NeckRingOn = Field<bool>("isNeckRingEnabled");
        internal static readonly AccessTools.FieldRef<KerbalEVA, List<Collider>> LaddersInReach = Field<List<Collider>>("currentLadderTriggers");

        internal static readonly Func<KerbalEVA, bool> StandsOnSomething = Method<Func<KerbalEVA, bool>>("SurfaceContact");
        internal static readonly Action<KerbalEVA, bool> ToggleJetpack = Method<Action<KerbalEVA, bool>>("ToggleJetpack", typeof(bool));
        internal static readonly Action<KerbalEVA> UpdateJetpackEffects = Method<Action<KerbalEVA>>("updateJetpackEffects");
        internal static readonly Action<KerbalEVA> UpdateVisor = Method<Action<KerbalEVA>>("UpdateVisorPosition");
        internal static readonly Action<KerbalEVA> LetGoOfTheGround = Method<Action<KerbalEVA>>("RemoveRBAnchor");

        private static AccessTools.FieldRef<KerbalEVA, T> Field<T>(string name) => AccessTools.FieldRefAccess<KerbalEVA, T>(name);

        private static T Method<T>(string name, params Type[] parameters) where T : Delegate =>
            AccessTools.MethodDelegate<T>(AccessTools.Method(typeof(KerbalEVA), name, parameters));
    }
}
