using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LmpClient.Systems.KerbalSys;
using LmpClient.Systems.Lock;
using LmpClient.Systems.TimeSync;
using LmpClient.Systems.VesselProtoSys;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// For random play: all that a game knows of the world in one answer, so that it can be compared with the others and the server.
    /// </summary>
    internal static class PlayCommands
    {
        /// <summary>Scenarios that begin after others send kerbals home whose vessel an admin removed. Here nobody may be left over.</summary>
        internal static bool CrewIsNotSentHome;

        private static readonly List<float> Heard = new List<float>();
        private static string _hearsOf;

        /// <summary>From now on this game remembers in which order the news about a kerbal arrive. Without a name it answers that.</summary>
        internal static object HearNews(string[] args)
        {
            if (args.Length == 0) return Heard;
            Heard.Clear();
            return _hearsOf = args[0];
        }

        /// <summary>So much news about a kerbal at once. Its courage is the number, or counts from the third argument. Answers how brave it was.</summary>
        internal static object TellNews(string[] args)
        {
            var kerbal = HighLogic.CurrentGame.CrewRoster[args[0]];
            var before = kerbal.courage;
            var first = args.Length > 2 ? float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 1;
            for (var i = 0; i < int.Parse(args[1]); i++)
            {
                kerbal.courage = first + i;
                KerbalSystem.Singleton.MessageSender.SendKerbal(kerbal);
            }
            return before;
        }

        /// <summary>Two versions of the active vessel at once. The second one has the name.</summary>
        internal static object RenameTwice(string[] args)
        {
            var vessel = FlightGlobals.ActiveVessel;
            foreach (var name in new[] { "Not " + args[0], args[0] })
            {
                vessel.vesselName = name;
                VesselProtoSystem.Singleton.MessageSender.SendVesselMessage(vessel);
            }
            return null;
        }

        [HarmonyPatch(typeof(KerbalSystem), "LoadKerbal")]
        private static class HearingNews
        {
            private static void Prefix(ConfigNode crewNode)
            {
                if (crewNode.GetValue("name") == _hearsOf) Heard.Add(float.Parse(crewNode.GetValue("brave"), System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        private static bool _leavesWithNews;

        /// <summary>This game goes to the space center in the moment when it would read the next news about a kerbal: the old scene still runs, but its game is saved.</summary>
        internal static object LeaveWithNews() => _leavesWithNews = true;

        [HarmonyPatch(typeof(KerbalSystem), "ProcessKerbalQueue")]
        private static class LeavingWithNews
        {
            private static void Prefix()
            {
                if (!_leavesWithNews || KerbalSystem.Singleton.KerbalsToProcess.IsEmpty) return;
                _leavesWithNews = false;
                Debug.Log("[Harness]: leaves with news about a kerbal");
                Harness.LoadScene(new[] { nameof(GameScenes.SPACECENTER) });
            }
        }

        internal static object World() => new Dictionary<string, object>
        {
            ["vessels"] = Vessels().ToDictionary(v => v.id.ToString(), Describe),
            ["unloadable"] = VesselProtoSystem.Singleton.VesselsUnableToLoad.ToList(),
            ["kerbals"] = HighLogic.CurrentGame.CrewRoster.Kerbals(ProtoCrewMember.KerbalType.Crew).ToDictionary(k => k.name, k => k.rosterStatus.ToString()),
            ["locks"] = LockSystem.LockQuery.GetAllLocks().Select(l => l.ToString()).OrderBy(l => l).ToList(),
            ["career"] = Career(),
            ["dialogs"] = UnityEngine.Object.FindObjectsOfType<PopupDialog>().Select(d => d.dialogToDisplay == null ? d.name : $"{d.dialogToDisplay.name}: {d.dialogToDisplay.title}").ToList(),
            ["inputLocks"] = InputLockManager.lockStack.Keys.ToList(),
            ["behind"] = Planetarium.fetch == null ? 0 : TimeSyncSystem.UniversalTime - Planetarium.GetUniversalTime(),
            ["rate"] = TimeWarp.fetch == null ? 1 : TimeWarp.CurrentRate,
            ["frame"] = Time.frameCount,
            ["seconds"] = Time.realtimeSinceStartup,
        };

        private static IEnumerable<Vessel> Vessels() => FlightGlobals.fetch == null ? Enumerable.Empty<Vessel>()
            : FlightGlobals.Vessels.Where(v => v != null && v.vesselType != VesselType.SpaceObject);

        private static object Describe(Vessel vessel)
        {
            var parts = vessel.loaded ? vessel.parts.Select(p => p.flightID).ToList() : vessel.protoVessel?.protoPartSnapshots.Select(p => p.flightID).ToList();
            return new Dictionary<string, object>
            {
                ["name"] = vessel.vesselName,
                ["type"] = vessel.vesselType.ToString(),
                ["active"] = HighLogic.LoadedSceneIsFlight && vessel == FlightGlobals.ActiveVessel,
                ["loaded"] = vessel.loaded,
                ["packed"] = vessel.packed,
                ["situation"] = vessel.situation.ToString(),
                ["body"] = vessel.mainBody.name,
                ["lat"] = vessel.latitude,
                ["lon"] = vessel.longitude,
                ["alt"] = vessel.altitude,
                ["axis"] = vessel.orbit.semiMajorAxis,
                ["speed"] = vessel.srfSpeed,
                ["parts"] = parts,
                ["seats"] = VesselCommands.Seats(vessel),
                ["crew"] = vessel.GetVesselCrew().Select(k => k.name).OrderBy(n => n).ToList(),
                ["freeSeats"] = vessel.loaded ? vessel.parts.Sum(p => p.CrewCapacity - p.protoModuleCrew.Count) : (int?)null,
                ["ports"] = vessel.loaded ? VesselCommands.PortsOf(vessel) : null,
                ["hasPort"] = (vessel.loaded ? vessel.parts.Select(p => p.partInfo) : vessel.protoVessel?.protoPartSnapshots.Select(p => p.partInfo))
                    ?.Any(p => p?.partPrefab != null && p.partPrefab.FindModuleImplementing<ModuleDockingNode>() != null),
                ["parachutes"] = vessel.loaded ? vessel.FindPartModulesImplementing<ModuleParachute>().Select(p => p.deploymentState.ToString()).ToList() : null,
                ["openSeats"] = vessel.loaded ? vessel.FindPartModulesImplementing<KerbalSeat>().Count(s => s.Occupant == null) : (int?)null,
            };
        }

        /// <summary>Begins the first strategy that KSP allows, as in the administration building. Answers its name</summary>
        internal static object BeginStrategy()
        {
            var strategy = Strategies.StrategySystem.Instance.Strategies.First(s => !s.IsActive && s.CanBeActivated(out _));
            if (!strategy.Activate()) throw new InvalidOperationException("KSP refused " + strategy.Config.Name);
            return strategy.Config.Name;
        }

        /// <summary>As a contract does that lends a part, or takes it back</summary>
        internal static object ExperimentalPart(string[] args)
        {
            var part = PartLoader.getPartInfoByName(args[0]);
            if (bool.Parse(args[1])) ResearchAndDevelopment.AddExperimentalPart(part);
            else ResearchAndDevelopment.RemoveExperimentalPart(part);
            return null;
        }

        private static object Career()
        {
            if (Funding.Instance == null && ResearchAndDevelopment.Instance == null) return null;
            var contracts = Contracts.ContractSystem.Instance;
            return new Dictionary<string, object>
            {
                ["funds"] = Funding.Instance == null ? (double?)null : Funding.Instance.Funds,
                ["science"] = ResearchAndDevelopment.Instance == null ? (float?)null : ResearchAndDevelopment.Instance.Science,
                ["reputation"] = Reputation.Instance == null ? (float?)null : Reputation.Instance.reputation,
                ["technologies"] = AssetBase.RnDTechTree.GetTreeTechs().Select(t => t.techID)
                    .Where(t => ResearchAndDevelopment.GetTechnologyState(t) == RDTech.State.Available).OrderBy(t => t).ToList(),
                ["milestones"] = ProgressTracking.Instance == null ? null : MilestoneCommands.Known(),
                ["strategies"] = Strategies.StrategySystem.Instance == null ? null : Strategies.StrategySystem.Instance.Strategies.Where(s => s.IsActive)
                    .Select(s => s.Config.Name).OrderBy(s => s).ToList(),
                ["experimentalParts"] = ResearchAndDevelopment.Instance == null ? null : HarmonyLib.Traverse.Create(ResearchAndDevelopment.Instance)
                    .Field<Dictionary<AvailablePart, int>>("experimentalPartsStock").Value.ToDictionary(p => p.Key.name, p => p.Value),
                ["contracts"] = contracts == null ? null : contracts.Contracts.Where(c => c.ContractState == global::Contracts.Contract.State.Active)
                    .Select(c => c.ContractGuid.ToString()).OrderBy(c => c).ToList(),
                ["buildings"] = Enum.GetValues(typeof(SpaceCenterFacility)).Cast<SpaceCenterFacility>()
                    .ToDictionary(f => f.ToString(), f => ScenarioUpgradeableFacilities.GetFacilityLevel(f)),
            };
        }
    }
}
