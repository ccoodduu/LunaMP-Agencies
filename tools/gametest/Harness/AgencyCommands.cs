using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Contracts;
using HarmonyLib;
using KSP.UI.Screens;
using LmpClient.Systems.SettingsSys;

namespace LmpTestHarness
{
    /// <summary>
    /// What this player's agency owns, and a launch the way a player does it. Reads LMP's agencies through reflection, so the
    /// harness also builds against plain LunaMultiplayer.
    /// </summary>
    internal static class AgencyCommands
    {
        private static Traverse Agencies => Traverse.Create(
            AccessTools.Property(AccessTools.TypeByName("LmpClient.Systems.Agency.AgencySystem"), "Singleton").GetValue(null));

        public static object State()
        {
            var agencies = Agencies;
            return new Dictionary<string, object>
            {
                ["id"] = agencies.Property("MyAgencyId").GetValue(),
                ["name"] = agencies.Method("GetMyAgency").GetValue() is object mine ? Traverse.Create(mine).Field("Name").GetValue() : null,
                ["reputation"] = Reputation.Instance != null ? Reputation.Instance.reputation : (float?)null,
                ["funds"] = Funding.Instance != null ? Funding.Instance.Funds : (double?)null,
                ["fundsOnServer"] = ((System.Collections.IEnumerable)agencies.Field("KnownAgencies").GetValue()).Cast<object>().Select(Traverse.Create)
                    .ToDictionary(a => a.Property("Key").GetValue().ToString(), a => a.Property("Value").Field("Funds").GetValue()),
                ["launched"] = ((System.Collections.IEnumerable)agencies.Field("KnownAgencies").GetValue()).Cast<object>().Select(Traverse.Create)
                    .ToDictionary(a => a.Property("Key").GetValue().ToString(), a => a.Property("Value").Field("VesselsLaunched").GetValue()),
                ["sites"] = agencies.Property("LaunchSitesSnapshot").Property("Assignments").GetValue(),
                ["contracts"] = Contracts(Contract.State.Offered)?.Select(c => c.ContractGuid).ToList(),
                ["accepted"] = Contracts(Contract.State.Active)?.Select(c => c.ContractGuid).ToList(),
                ["craft"] = agencies.Field("VesselAgencyMap").GetValue(),
                ["kerbals"] = HighLogic.CurrentGame.CrewRoster.Crew.ToDictionary(k => k.name, k => k.rosterStatus.ToString()),
            };
        }

        private static IEnumerable<Contract> Contracts(Contract.State state) =>
            ContractSystem.Instance == null ? null : ContractSystem.Instance.Contracts.Where(c => c.ContractState == state);

        public static object AcceptContract()
        {
            var contract = Contracts(Contract.State.Offered).First();
            if (!contract.Accept()) throw new InvalidOperationException("KSP refused the contract");
            return contract.ContractGuid;
        }

        /// <summary>
        /// Sends what a button in the agency window sends: the method of LMP's message sender and its arguments.
        /// </summary>
        public static object Send(string[] args)
        {
            var sender = Agencies.Property("MessageSender").GetValue();
            var method = AccessTools.Method(sender.GetType(), args[0]);
            method.Invoke(sender, method.GetParameters().Zip(args.Skip(1), (p, text) => p.ParameterType == typeof(Guid) ? new Guid(text) : (object)text).ToArray());
            return null;
        }

        /// <summary>
        /// How the requests to dock stand, the newest last.
        /// </summary>
        public static object DockAnswers() => ((System.Collections.IEnumerable)Agencies.Method("GetDockRequests").GetValue()).Cast<object>()
            .OrderBy(r => Traverse.Create(r).Property("ExpiresUtcTicks").GetValue<long>()).Select(r => Traverse.Create(r).Property("Status").GetValue().ToString()).ToList();

        /// <summary>
        /// Accepts every request to dock to a vessel of this player's agency, like the button in the agency window.
        /// </summary>
        public static object AcceptDocking(string[] args)
        {
            var requests = ((System.Collections.IEnumerable)Agencies.Property("PendingDockRequests").GetValue()).Cast<object>()
                .Select(r => Traverse.Create(r).Property("RequestId").GetValue<Guid>()).ToList();
            foreach (var request in requests) Agencies.Property("MessageSender").Method("RespondDock", request, true).GetValue();
            return requests.Count;
        }

        /// <summary>
        /// Lets the players of another agency use our vessel, as its owner can in the window of the agencies.
        /// </summary>
        public static object AddCoOwner(string[] args)
        {
            Agencies.Property("MessageSender").Method("SendOwnershipCommand", LmpCommon.Agency.VesselOwnershipOperation.AddCoOwner, new Guid(args[0]), new Guid(args[1]),
                LmpCommon.Agency.VesselDockingPolicy.Nobody).GetValue();
            return null;
        }

        public static object Create(string[] args)
        {
            Agencies.Property("MessageSender").Method("SendCreate", args[0]).GetValue();
            return null;
        }

        public static object Join(string[] args)
        {
            Agencies.Property("MessageSender").Method("SendJoinRequest", new Guid(args[0])).GetValue();
            return null;
        }

        /// <summary>
        /// Takes everybody in who asked to join, like the button in the agency window. Answers how many did.
        /// </summary>
        public static object AcceptJoin()
        {
            var requests = ((System.Collections.IEnumerable)Agencies.Field("PendingIncomingRequests").GetValue()).Cast<object>().Select(Traverse.Create)
                .Select(r => new { Agency = r.Field("AgencyId").GetValue<Guid>(), Player = r.Field("PlayerUniqueId").GetValue<string>() }).ToList();
            foreach (var request in requests) Agencies.Property("MessageSender").Method("SendApproveJoin", request.Agency, request.Player).GetValue();
            return requests.Count;
        }

        /// <summary>
        /// Shows all craft of this player's agency to another agency, or hides them again, like the button in the agency window.
        /// </summary>
        public static object ShareCraft(string[] args)
        {
            var request = (Guid)AccessTools.Method(Visibility, "SetAgencyShare").Invoke(null, new object[] { new Guid(args[0]), bool.Parse(args[1]) });
            if (request == Guid.Empty) throw new InvalidOperationException("The visibility settings did not arrive yet");
            return null;
        }

        public static bool? CanSee(Vessel vessel) =>
            (bool?)(Visibility == null ? null : AccessTools.Method(Visibility, "CanSee", new[] { typeof(Vessel) }).Invoke(null, new object[] { vessel }));

        /// <summary>
        /// All buildings of a career, without paying. The others hear of it. Answers how far the tracking station is, from 0 to 1. Before that
        /// a career has no maneuver nodes.
        /// </summary>
        public static object UpgradeBuildings(string[] args)
        {
            if (HighLogic.CurrentGame.Mode != Game.Modes.CAREER) return 1;
            foreach (var building in UnityEngine.Object.FindObjectsOfType<Upgradeables.UpgradeableFacility>().Where(b => args.Length > 0 && b.FacilityLevel < b.MaxLevel))
                building.SetLevel(building.MaxLevel);
            return ScenarioUpgradeableFacilities.GetFacilityLevel(SpaceCenterFacility.TrackingStation);
        }

        private static readonly Type Visibility = AccessTools.TypeByName("LmpClient.Systems.Agency.VisibilityClient");

        /// <summary>
        /// Clicks the launch pad or runway in the space center and launches a craft there. KSP's checks before a launch and LMP's
        /// rules for launch sites decide. Answers why the click was refused, or null when the launch began.
        /// </summary>
        public static object ClickLaunchSite(string[] args)
        {
            var type = args[1] == "Runway" ? EditorFacility.SPH : EditorFacility.VAB;
            var facility = UnityEngine.Object.FindObjectsOfType<LaunchSiteFacility>().First(f => f.facilityType == type);
            var craft = SaveCraft(args[0], type);

            var opened = false;
            EventData<GameEvents.VesselSpawnInfo>.OnEvent open = _ => opened = true;
            GameEvents.onGUILaunchScreenSpawn.Add(open);
            AccessTools.Method(typeof(LaunchSiteFacility), "OnClicked").Invoke(facility, null);
            GameEvents.onGUILaunchScreenSpawn.Remove(open);
            if (!opened)
                return AccessTools.Method(AccessTools.TypeByName("LmpClient.Systems.Agency.LaunchSiteAccess"), "GetBlockReason").Invoke(null, new object[] { args[1] })
                       ?? throw new InvalidOperationException("KSP did not open the launch dialog" + Questions());

            GameEvents.onGUILaunchScreenDespawn.Fire();
            if (facility.launchSiteName != args[1]) throw new InvalidOperationException("The dialog would launch from " + facility.launchSiteName);
            FlightDriver.LaunchSiteName = null;
            AccessTools.Method(typeof(LaunchSiteFacility), "shipSelected").Invoke(facility, new object[] { craft, HighLogic.CurrentGame.flagURL, Harness.Crew(craft) });
            // With paid designs the server is asked first, and the launch goes on after its answer.
            if (!SettingsSystem.ServerSettings.AgencyTooling && FlightDriver.LaunchSiteName != args[1]) throw new InvalidOperationException("KSP's checks before the launch stopped it" + Questions());
            return null;
        }

        private static string Questions() => ": " + string.Join(", ", UnityEngine.Object.FindObjectsOfType<PopupDialog>().Select(d => d.name));

        /// <summary>
        /// The dialog only offers what the player built, and warns when it is not made for the site.
        /// </summary>
        private static string SaveCraft(string craft, EditorFacility type)
        {
            var folder = Path.Combine(KSPUtil.ApplicationRootPath, "saves", HighLogic.SaveFolder, "Ships", type.ToString());
            Directory.CreateDirectory(folder);
            var saved = Path.Combine(folder, Path.GetFileName(craft));
            File.WriteAllText(saved, File.ReadAllText(Path.Combine(KSPUtil.ApplicationRootPath, "Ships", craft)).Replace("type = VAB", "type = " + type));
            return saved;
        }
    }
}
