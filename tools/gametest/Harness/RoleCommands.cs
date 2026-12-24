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
        /// press &lt;part&gt; &lt;button&gt; | set &lt;part&gt; &lt;field&gt; &lt;value&gt; | flow &lt;part&gt; &lt;resource&gt; | open &lt;part&gt; &lt;other part&gt;
        /// | pump &lt;part&gt; &lt;resource&gt; | stop &lt;part&gt; &lt;resource&gt; | priority &lt;part&gt; &lt;how much earlier&gt;. Opens the menu of the part and uses it like the mouse. Pumping needs the
        /// menus of both tanks, opened a moment before. Answers from how many tanks KSP pumps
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
                case "open":
                    // A second menu needs a key.
                    _keepsMenus = true;
                    foreach (var one in new[] { PartOf(args[2]), part }.Where(p => UIPartActionController.Instance.GetItem(p, false) == null))
                        UIPartActionController.Instance.SpawnPartActionWindow(one);
                    _keepsMenus = false;
                    break;
                case "pump":
                    var transfer = Shown<UIPartActionResourceTransfer>(UIPartActionController.Instance.GetItem(part, false), r => r.Resource.resourceName == args[2]);
                    AccessTools.Method(typeof(UIPartActionResourceTransfer), "OnBtnIn").Invoke(transfer, null);
                    return transfer.Targets.Count(t => t.gameObject.activeInHierarchy && t.State == UIPartActionResourceTransfer.FlowState.Out);
                case "priority":
                    part.ChangeResourcePriority(int.Parse(args[2]));
                    break;
                case "stop":
                    AccessTools.Method(typeof(UIPartActionResourceTransfer), "OnBtnStop").Invoke(Shown<UIPartActionResourceTransfer>(UIPartActionController.Instance.GetItem(part, false), r => r.Resource.resourceName == args[2]), null);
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
        /// Moves a part to another stage, as somebody does who drags its icon: restage &lt;part&gt; &lt;stage&gt;
        /// </summary>
        public static object Restage(string[] args) => PartOf(args[0]).inverseStage = int.Parse(args[1]);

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
                ["stages"] = vessel.parts.Where(p => p.stagingOn).ToDictionary(p => p.flightID.ToString(), p => p.inverseStage),
                ["sas"] = vessel.ActionGroups[KSPActionGroup.SAS],
                ["groups"] = new[] { KSPActionGroup.Custom01, KSPActionGroup.Gear, KSPActionGroup.Light, KSPActionGroup.Abort }.ToDictionary(g => g.ToString(), g => vessel.ActionGroups[g]),
                ["engines"] = vessel.FindPartModulesImplementing<ModuleEngines>().GroupBy(e => e.part.flightID).ToDictionary(e => e.Key.ToString(),
                    e => new Dictionary<string, object> { ["on"] = e.First().EngineIgnited, ["limit"] = e.First().thrustPercentage, ["stage"] = e.First().part.inverseStage,
                        ["twins"] = e.First().part.symmetryCounterparts.Select(p => p.flightID.ToString()).ToList() }),
                ["tanks"] = vessel.parts.Where(p => p.Resources.Contains("LiquidFuel")).ToDictionary(p => p.flightID.ToString(), p => new Dictionary<string, object>
                {
                    ["open"] = p.Resources.Get("LiquidFuel").flowState, ["amount"] = p.Resources.Get("LiquidFuel").amount, ["stage"] = p.inverseStage,
                    ["priority"] = p.resourcePriorityOffset,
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
            return Shown(menu, isIt);
        }

        private static T Shown<T>(UIPartActionWindow menu, Func<T, bool> isIt) where T : UIPartActionItem
        {
            if (menu == null) throw new InvalidOperationException("The menu is closed");
            return menu.ListItems.OfType<T>().FirstOrDefault(isIt) ?? throw new InvalidOperationException(
                $"The menu has no such {typeof(T).Name}, only {string.Join(", ", menu.ListItems.Select(i => i.GetType().Name).Distinct().ToArray())}");
        }
    }
}
