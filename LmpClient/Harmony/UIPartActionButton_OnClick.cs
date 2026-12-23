using HarmonyLib;
using LmpClient.Events;
using LmpClient.ModuleStore;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// This harmony patch is intended to trigger an event when pressing a part action button
    /// </summary>
    [HarmonyPatch(typeof(UIPartActionButton))]
    [HarmonyPatch("OnClick")]
    public class UIPartActionButton_OnClick
    {
        [HarmonyPrefix]
        private static void PrefixOnClick(UIPartActionButton __instance, ref PartModule ___partModule, ref BaseEvent ___evt)
        {
            if (__instance.IsModule && ___partModule != null && ___evt != null) TellOthers(___partModule, ___evt);
        }

        /// <summary>
        /// The button is about to be pressed
        /// </summary>
        internal static void TellOthers(PartModule module, BaseEvent button)
        {
            if (FieldModuleStore.CustomizedModuleBehaviours.TryGetValue(module.moduleName, out var moduleCustomization) &&
                moduleCustomization.CustomizedMethods.ContainsKey(button.name))
            {
                PartModuleEvent.onPartModuleMethodCalling.Fire(module, button.name);
            }
        }
    }
}
