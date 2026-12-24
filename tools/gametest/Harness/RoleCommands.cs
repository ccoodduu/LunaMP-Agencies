using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using KSP.UI.Screens;

namespace LmpTestHarness
{
    /// <summary>
    /// What an engineer does with a vessel, through KSP's own menus, and what became of it.
    /// </summary>
    internal static class RoleCommands
    {
        /// <summary>
        /// press &lt;part&gt; &lt;button&gt; | set &lt;part&gt; &lt;field&gt; &lt;value&gt; | flow &lt;part&gt; &lt;resource&gt; | pump &lt;part&gt; &lt;resource&gt; &lt;from part&gt;
        /// | stop &lt;part&gt; &lt;resource&gt;. Opens the menu of the part and uses it like the mouse
        /// </summary>
        public static object Menu(string[] args)
        {
            // KSP hides the menus in the cabin.
            if (CameraManager.Instance.currentCameraMode != CameraManager.CameraMode.Flight) CameraManager.Instance.SetCameraFlight();
            var part = PartOf(args[1]);
            switch (args[0])
            {
                case "press":
                    Item<UIPartActionButton>(part, b => b.Evt.name == args[2]).OnClick();
                    break;
                case "set":
                    var slider = Item<UIPartActionFieldItem>(part, f => f.Field.name == args[2]);
                    AccessTools.Method(typeof(UIPartActionFieldItem), "SetFieldValue").Invoke(slider,
                        new[] { Convert.ChangeType(args[3], slider.Field.FieldInfo.FieldType, CultureInfo.InvariantCulture) });
                    break;
                case "flow":
                    AccessTools.Method(typeof(UIPartActionResource), "FlowBtnToggled").Invoke(Item<UIPartActionResource>(part, r => r.Resource.resourceName == args[2]), null);
                    break;
                case "pump":
                    // KSP offers it while the menus of two tanks are open, which needs a key.
                    _keepsMenus = true;
                    UIPartActionController.Instance.SpawnPartActionWindow(PartOf(args[3]));
                    UIPartActionController.Instance.SpawnPartActionWindow(part);
                    _keepsMenus = false;
                    AccessTools.Method(typeof(UIPartActionResourceTransfer), "OnBtnIn").Invoke(Item<UIPartActionResourceTransfer>(part, r => r.Resource.resourceName == args[2]), null);
                    break;
                case "stop":
                    AccessTools.Method(typeof(UIPartActionResourceTransfer), "OnBtnStop").Invoke(Item<UIPartActionResourceTransfer>(part, r => r.Resource.resourceName == args[2]), null);
                    break;
            }

            return null;
        }

        private static bool _keepsMenus;

        [HarmonyPatch(typeof(UIPartActionController), "GetSelectionModifier")]
        private static class SelectionKey
        {
            private static void Postfix(ref bool __result) => __result |= _keepsMenus;
        }

        /// <summary>
        /// Sets how much of a resource a part has: settank &lt;part&gt; &lt;resource&gt; &lt;amount&gt;
        /// </summary>
        public static object SetTank(string[] args) => PartOf(args[0]).Resources.Get(args[1]).amount = double.Parse(args[2], CultureInfo.InvariantCulture);

        /// <summary>
        /// The stages, the action groups, and for each engine and tank what an engineer can change.
        /// </summary>
        public static object State()
        {
            var vessel = FlightGlobals.ActiveVessel;
            return new Dictionary<string, object>
            {
                ["stage"] = vessel.currentStage,
                ["parts"] = vessel.parts.Count,
                ["groups"] = new[] { KSPActionGroup.Custom01, KSPActionGroup.Gear, KSPActionGroup.Light, KSPActionGroup.Abort }.ToDictionary(g => g.ToString(), g => vessel.ActionGroups[g]),
                ["engines"] = vessel.FindPartModulesImplementing<ModuleEngines>().GroupBy(e => e.part.flightID).ToDictionary(e => e.Key.ToString(),
                    e => new Dictionary<string, object> { ["on"] = e.First().EngineIgnited, ["limit"] = e.First().thrustPercentage, ["stage"] = e.First().part.inverseStage }),
                ["tanks"] = vessel.parts.Where(p => p.Resources.Contains("LiquidFuel")).ToDictionary(p => p.flightID.ToString(), p => new Dictionary<string, object>
                {
                    ["open"] = p.Resources.Get("LiquidFuel").flowState, ["amount"] = p.Resources.Get("LiquidFuel").amount, ["stage"] = p.inverseStage,
                }),
                ["locks"] = InputLockManager.lockStack.ToDictionary(l => l.Key, l => ((ControlTypes)l.Value).ToString()),
            };
        }

        private static Part PartOf(string flightId) => FlightGlobals.ActiveVessel.parts.First(p => p.flightID == uint.Parse(flightId));

        private static T Item<T>(Part part, Func<T, bool> isIt) where T : UIPartActionItem
        {
            var menus = UIPartActionController.Instance;
            var menu = menus.GetItem(part, false);
            if (menu == null)
            {
                menus.SpawnPartActionWindow(part);
                menu = menus.GetItem(part, false);
            }

            menu.displayDirty = true;
            menu.UpdateWindow();
            return menu.ListItems.OfType<T>().FirstOrDefault(isIt) ?? throw new InvalidOperationException(
                $"The menu has no such {typeof(T).Name}, only {string.Join(", ", menu.ListItems.Select(i => i.GetType().Name).Distinct().ToArray())}");
        }
    }
}
