using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using KSP.UI.Screens;
using UnityEngine;
using Upgradeables;

namespace LmpTestHarness
{
    internal static class UpgradeCommands
    {
        private static UpgradeableFacility Facility(string name) =>
            Resources.FindObjectsOfTypeAll<UpgradeableFacility>().First(f => f.id == "SpaceCenter/" + name);

        /// <summary>
        /// upgrade &lt;building&gt; [Downgrade]: what the button in KSP's menu of a building in the space center does. Answers why KSP or LMP refused, or
        /// null.
        /// </summary>
        public static object Upgrade(string[] args)
        {
            var building = UnityEngine.Object.FindObjectsOfType<SpaceCenterBuilding>().First(b => b.Facility && b.Facility.id == "SpaceCenter/" + args[0]);
            var before = building.Facility.FacilityLevel;
            var action = Enum.Parse(typeof(KSCFacilityContextMenu.DismissAction), args.Length > 1 ? args[1] : "Upgrade");
            AccessTools.Method(typeof(SpaceCenterBuilding), "OnContextMenuDismissed").Invoke(building, new[] { action });
            var refusal = UnityEngine.Object.FindObjectsOfType<PopupDialog>().FirstOrDefault(d => d.dialogToDisplay?.name == "VesselObstruction");
            if (!refusal)
                return building.Facility.FacilityLevel != before ? null : string.Join(" / ", ScreenMessages.Instance.ActiveMessages.Select(m => m.message).ToArray());
            var reason = refusal.dialogToDisplay.message;
            refusal.Dismiss();
            return reason;
        }

        /// <summary>The level that is there, and the one that KSP has stored for the next scene and its own rules, from 0 to 1.</summary>
        public static object Level(string[] args)
        {
            var facility = Facility(args[0]);
            return new Dictionary<string, object>
            {
                ["shown"] = facility.FacilityLevel, ["max"] = facility.MaxLevel, ["stored"] = ScenarioUpgradeableFacilities.GetFacilityLevel(facility.id)
            };
        }
    }
}
