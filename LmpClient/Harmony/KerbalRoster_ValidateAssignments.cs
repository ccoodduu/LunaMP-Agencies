using HarmonyLib;
using LmpCommon.Enums;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// KSP sets an assigned kerbal to missing when no vessel has it aboard. This game may only not have that vessel: a part of it is not
    /// installed, or it did not arrive yet. The server knows all vessels and looks after lost kerbals.
    /// </summary>
    [HarmonyPatch(typeof(KerbalRoster))]
    [HarmonyPatch("ValidateAssignments")]
    public class KerbalRoster_ValidateAssignments
    {
        internal static bool IsRunning { get; private set; }

        [HarmonyPrefix]
        private static void PrefixValidateAssignments() => IsRunning = true;

        [HarmonyFinalizer]
        private static void FinalizerValidateAssignments() => IsRunning = false;
    }

    [HarmonyPatch(typeof(ProtoCrewMember))]
    [HarmonyPatch("StartRespawnPeriod")]
    public class ProtoCrewMember_StartRespawnPeriod
    {
        [HarmonyPrefix]
        private static bool PrefixStartRespawnPeriod()
            => MainSystem.NetworkState < ClientState.Connected || !KerbalRoster_ValidateAssignments.IsRunning;
    }
}
