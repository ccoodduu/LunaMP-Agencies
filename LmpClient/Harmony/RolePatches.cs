using HarmonyLib;
using KSP.UI.Screens;
using LmpClient.Systems.Aboard;
using LmpClient.Systems.VesselActionGroupSys;

namespace LmpClient.Harmony
{
    /// <summary>
    /// KSP's keys and buttons work for the engineer aboard a vessel that another player flies, but they only order. See docs/design/roles.md
    /// </summary>
    [HarmonyPatch(typeof(StageManager), nameof(StageManager.ActivateNextStage))]
    public class StageManager_Ordered
    {
        [HarmonyPrefix]
        private static bool Prefix()
        {
            if (!Orders.AreNeededFor(FlightGlobals.ActiveVessel)) return true;
            AboardSystem.Singleton.Orders.Stage();
            return false;
        }
    }

    [HarmonyPatch(typeof(ActionGroupList), nameof(ActionGroupList.ToggleGroup))]
    public class ActionGroupList_Ordered
    {
        [HarmonyPrefix]
        private static bool Prefix(ActionGroupList __instance, KSPActionGroup group)
        {
            if (VesselActionGroup.IsReceived || !Orders.AreNeededFor(__instance.v)) return true;
            // KSP toggles this group after it dropped a stage. The pilot's game does it there.
            if (group == KSPActionGroup.Stage) return false;
            // LMP switches others by itself, such as SAS after the vessel was built again.
            if (!Orders.IsOfTheEngineer(group)) return true;
            AboardSystem.Singleton.Orders.Toggle(group);
            return false;
        }
    }

    [HarmonyPatch(typeof(UIPartActionButton), "OnClick")]
    public class UIPartActionButton_Ordered
    {
        [HarmonyPrefix]
        private static bool Prefix(Part ___part, PartModule ___partModule, BaseEvent ___evt)
        {
            if (___part == null || ___evt == null || !Orders.AreNeededFor(___part.vessel)) return true;
            AboardSystem.Singleton.Orders.Press(___part, ___partModule, ___evt);
            return false;
        }
    }

    /// <summary>
    /// Switches and sliders also change here at once. That does nothing by itself, but the menu shows it.
    /// </summary>
    [HarmonyPatch(typeof(UIPartActionFieldItem), "SetFieldValue")]
    public class UIPartActionFieldItem_Ordered
    {
        [HarmonyPrefix]
        private static void Prefix(Part ___part, PartModule ___partModule, BaseField ___field, UI_Control ___control, object newValue)
        {
            if (___part == null || !Orders.AreNeededFor(___part.vessel)) return;

            AboardSystem.Singleton.Orders.Change(___part, ___partModule, ___field, newValue);
            if (___partModule == null || (___control.affectSymCounterparts & UI_Scene.Flight) == 0) return;
            var index = ___part.Modules.IndexOf(___partModule);
            foreach (var opposite in ___part.symmetryCounterparts)
                if (index < opposite.Modules.Count) AboardSystem.Singleton.Orders.Change(opposite, opposite.Modules[index], ___field, newValue);
        }
    }

    [HarmonyPatch(typeof(UIPartActionResource), "SetButtonState")]
    public class UIPartActionResource_Ordered
    {
        [HarmonyPrefix]
        private static void Prefix(PartResource ___resource, bool state, bool forceButton)
        {
            if (!forceButton && ___resource?.part != null && Orders.AreNeededFor(___resource.part.vessel)) AboardSystem.Singleton.Orders.Open(___resource, state);
        }
    }

    /// <summary>
    /// The menus call it in every frame while they pump, for the tank that gets something and for the one that gives it.
    /// </summary>
    [HarmonyPatch(typeof(Part), nameof(Part.TransferResource), typeof(PartResource), typeof(double), typeof(Part))]
    public class Part_TransferResource_Ordered
    {
        [HarmonyPrefix]
        private static void Prefix(PartResource resource, double amount, Part other)
        {
            // An intake or a drill fills its own part this way.
            if (amount > 0 && other != null && other != resource.part && Orders.AreNeededFor(resource.part.vessel)) AboardSystem.Singleton.Orders.Pump(resource, amount, other);
        }
    }

    /// <summary>
    /// Which tank is emptied first. It also changes here, so the menu shows it.
    /// </summary>
    [HarmonyPatch(typeof(Part), nameof(Part.ChangeResourcePriority))]
    public class Part_ChangeResourcePriority_Ordered
    {
        [HarmonyPrefix]
        private static void Prefix(Part __instance, int offset)
        {
            if (Orders.AreNeededFor(__instance.vessel)) AboardSystem.Singleton.Orders.ChangePriority(__instance, offset);
        }
    }

    [HarmonyPatch(typeof(Part), nameof(Part.ResetPri))]
    public class Part_ResetPri_Ordered
    {
        [HarmonyPrefix]
        private static void Prefix(Part __instance)
        {
            if (Orders.AreNeededFor(__instance.vessel)) AboardSystem.Singleton.Orders.ChangePriority(__instance, 0);
        }
    }
}
