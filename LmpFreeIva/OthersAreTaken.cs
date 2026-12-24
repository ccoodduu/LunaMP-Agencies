using HarmonyLib;
using LmpClient;
using LmpClient.Localization;
using LmpClient.Systems.Aboard;
using System.Reflection;

namespace LmpFreeIva
{
    /// <summary>
    /// FreeIva lets the player leave the seat with any kerbal and change to any kerbal in a seat. Not when it is another player or
    /// belongs to another agency.
    /// </summary>
    internal static class OthersAreTaken
    {
        private static readonly FieldInfo TargetedSeat = FreeIvaWalker.Need(AccessTools.Field(FreeIvaWalker.Addon, "TargetedSeat"), "TargetedSeat");

        public static void Patch()
        {
            var harmony = new Harmony("LunaMultiplayer.FreeIva");
            harmony.Patch(FreeIvaWalker.Need(AccessTools.Method(FreeIvaWalker.Addon, "Unbuckle"), "Unbuckle"),
                new HarmonyMethod(typeof(OthersAreTaken), nameof(PrefixUnbuckle)));
            harmony.Patch(FreeIvaWalker.Need(AccessTools.Method(FreeIvaWalker.Addon, "SwitchToKerbal"), "SwitchToKerbal"),
                new HarmonyMethod(typeof(OthersAreTaken), nameof(PrefixSwitchToKerbal)));
        }

        private static bool PrefixUnbuckle() => MayUse(CameraManager.Instance.IVACameraActiveKerbal?.crewMemberName);

        private static bool PrefixSwitchToKerbal(object __instance) => MayUse(((InternalSeat)TargetedSeat.GetValue(__instance))?.crew?.name);

        private static bool MayUse(string kerbalName)
        {
            if (kerbalName == null || AboardSystem.MayBe(kerbalName)) return true;

            LunaScreenMsg.PostScreenMessage(string.Format(LocalizationContainer.AboardText.CannotBe, kerbalName), 3f, ScreenMessageStyle.UPPER_CENTER);
            return false;
        }
    }
}
