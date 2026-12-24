using HarmonyLib;
using LmpClient.Systems.VesselEvaSys;
using UnityEngine;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// KSP moves the whole world when the active vessel is far from its origin, but not the joint that ties a standing kerbal or craft
    /// to the ground, and that pulls the vessel away by the same distance. KSP does not move the world while another craft stands near.
    /// But when LMP builds that craft again, it is gone for a moment.
    /// KSP ties the vessel to the ground again when it has stood still for a while.
    /// </summary>
    [HarmonyPatch(typeof(FloatingOrigin))]
    [HarmonyPatch("setOffset")]
    public class FloatingOrigin_SetOffset
    {
        private static readonly AccessTools.FieldRef<KerbalEVA, FixedJoint> KerbalJoint = AccessTools.FieldRefAccess<KerbalEVA, FixedJoint>("anchorJoint");
        private static readonly AccessTools.FieldRef<Vessel, FixedJoint> VesselJoint = AccessTools.FieldRefAccess<Vessel, FixedJoint>("joint");

        [HarmonyPrefix]
        private static void PrefixSetOffset()
        {
            var vessel = FlightGlobals.ActiveVessel;
            if (!vessel) return;

            // KSP removes a joint at the end of the frame, after the physics has pulled at it.
            if (vessel.evaController && KerbalJoint(vessel.evaController))
            {
                Object.DestroyImmediate(KerbalJoint(vessel.evaController));
                KerbalInternals.LetGoOfTheGround(vessel.evaController);
            }
            if (VesselJoint(vessel))
            {
                Object.DestroyImmediate(VesselJoint(vessel));
                vessel.ResetRBAnchor();
            }
        }
    }
}
