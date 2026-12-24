using HarmonyLib;
using LmpClient.Localization;
using LmpClient.Systems.Aboard;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// Nobody gets into the eyes of a kerbal that is another player. A player without a kerbal may look through anybody's.
    /// </summary>
    [HarmonyPatch(typeof(CameraManager), nameof(CameraManager.SetCameraIVA), typeof(Kerbal), typeof(bool))]
    public class CameraManager_SetCameraIVA
    {
        [HarmonyPrefix]
        private static bool PrefixSetCameraIVA(CameraManager __instance, ref Kerbal kerbal, ref bool __result)
        {
            if (kerbal == null || AboardSystem.IsFree(kerbal.crewMemberName)) return true;

            var own = AboardSystem.Singleton.OwnBody;
            if (own == null) return true;

            LunaScreenMsg.PostScreenMessage(string.Format(LocalizationContainer.AboardText.OtherPlayer, kerbal.crewMemberName), 3f, ScreenMessageStyle.UPPER_CENTER);
            __result = false;
            // KSP leaves the cabin when it is asked for the kerbal it already shows.
            if (__instance.currentCameraMode == CameraManager.CameraMode.IVA && __instance.IVACameraActiveKerbal == own) return false;

            kerbal = own;
            return true;
        }
    }

    /// <summary>
    /// The key for the cabin view goes to the kerbal the player is, KSP takes the first one in the vessel.
    /// </summary>
    [HarmonyPatch(typeof(CameraManager), nameof(CameraManager.SetCameraIVA), new global::System.Type[0])]
    public class CameraManager_SetCameraIVA_Any
    {
        [HarmonyPrefix]
        private static bool PrefixSetCameraIVA(CameraManager __instance, ref bool __result)
        {
            var own = AboardSystem.Singleton.OwnBody;
            var isInside = __instance.currentCameraMode == CameraManager.CameraMode.IVA;
            if (own == null || isInside && !AboardSystem.Singleton.AnyOtherPlayerIsCrew) return true;

            __result = __instance.SetCameraIVA(own, __instance.IVACameraActiveKerbal != own);
            return false;
        }
    }

    [HarmonyPatch(typeof(CameraManager), nameof(CameraManager.NextCameraIVA))]
    public class CameraManager_NextCameraIVA
    {
        [HarmonyPrefix]
        private static bool PrefixNextCameraIVA(CameraManager __instance)
        {
            if (!AboardSystem.Singleton.AnyOtherPlayerIsCrew || AboardSystem.Singleton.OwnKerbal == null) return true;

            var next = AboardSystem.Singleton.NextBody();
            if (next != null && __instance.SetCameraIVA(next, true)) GameEvents.OnIVACameraKerbalChange.Fire(next);
            return false;
        }
    }
}
