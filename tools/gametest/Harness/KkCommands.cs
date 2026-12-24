using HarmonyLib;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// The bases of Kerbal Konstructs, which is not there in most runs. So its members are found by name.
    /// </summary>
    internal static class KkCommands
    {
        private static readonly Type Manager = AccessTools.TypeByName("KerbalKonstructs.Core.LaunchSiteManager");

        public static void Register(Verbs verbs)
        {
            verbs["kksites"] = _ => Manager == null ? null : Sites();
            verbs["kkchoose"] = a => { AccessTools.Method(Manager, "setLaunchSite").Invoke(null, new[] { Site(string.Join(" ", a)) }); return null; };
            verbs["preflight"] = a => Checks(string.Join(" ", a));
            verbs["validsites"] = _ => EditorDriver.ValidLaunchSites;
            verbs["goto"] = GoTo;
            verbs["kkraise"] = Raise;
            verbs["opensites"] = _ => { UnityEngine.Object.FindObjectOfType<KSP.UI.UILaunchsiteController>().OnPointerEnter(null); return null; };
            verbs["spawnpoint"] = a => Place(string.Join(" ", a));
        }

        private static IEnumerable<object> All => (IEnumerable<object>)AccessTools.Field(Manager, "allLaunchSites").GetValue(null) ?? new object[0];

        private static object Site(string name) => All.First(s => (string)Get(s, "LaunchSiteName") == name);

        private static object Get(object of, string member) => Traverse.Create(of).Field(member).FieldExists()
            ? Traverse.Create(of).Field(member).GetValue()
            : Traverse.Create(of).Property(member).GetValue();

        private static object Sites() => All.ToDictionary(s => (string)Get(s, "LaunchSiteName"), s =>
        {
            var instance = Get(s, "staticInstance");
            return new
            {
                open = Get(s, "isOpen"),
                type = Get(s, "LaunchSiteType").ToString(),
                group = Get(instance, "Group"),
                shown = Get(instance, "isActive"),
            };
        });

        /// <summary>Lifts all buildings of a base by some meters and saves, like the editor of the mod</summary>
        private static object Raise(string[] args)
        {
            var api = AccessTools.TypeByName("KerbalKonstructs.API");
            var group = AccessTools.Method(api, "GetGroupCenter").Invoke(null, new object[] { args[0], "Kerbin" });
            var height = AccessTools.Field(group.GetType(), "RadiusOffset");
            height.SetValue(group, (float)height.GetValue(group) + float.Parse(args[1], CultureInfo.InvariantCulture));
            AccessTools.Method(group.GetType(), "Update").Invoke(group, null);
            AccessTools.Method(api, "Save").Invoke(null, null);
            return height.GetValue(group);
        }

        /// <summary>The checks before a launch of the craft in the editor from that site, and which of them it passes</summary>
        private static object Checks(string site)
        {
            var check = AccessTools.Method(typeof(EditorLogic), "GetStockPreFlightCheck").Invoke(EditorLogic.fetch, new object[] { site });
            return ((List<PreFlightTests.IPreFlightTest>)AccessTools.Field(typeof(PreFlightCheck), "tests").GetValue(check))
                .GroupBy(t => t.GetType().Name).ToDictionary(g => g.Key, g => g.All(t => t.Test()));
        }

        /// <summary>
        /// Puts the active vessel above a place on the planet and lets it sink to the ground, like KSP's cheat menu
        /// </summary>
        private static object GoTo(string[] args)
        {
            double Number(int index) => double.Parse(args[index], CultureInfo.InvariantCulture);
            var body = FlightGlobals.ActiveVessel.mainBody;
            FlightGlobals.fetch.SetVesselPosition(FlightGlobals.Bodies.IndexOf(body), Number(0), Number(1), Number(2), 0, 90, true, true);
            return null;
        }

        /// <summary>Where a craft would stand that launches from there now</summary>
        private static object Place(string site)
        {
            var facility = PSystemSetup.Instance.GetSpaceCenterFacility(site);
            var point = facility.GetSpawnPoint(site);
            facility.hostBody.GetLatLonAlt(point.GetSpawnPointTransform().position, out var lat, out var lon, out var alt);
            return new Dictionary<string, object> { ["lat"] = lat, ["lon"] = lon, ["alt"] = alt, ["knownLat"] = point.latitude, ["knownLon"] = point.longitude, ["knownAlt"] = point.altitude };
        }
    }
}
