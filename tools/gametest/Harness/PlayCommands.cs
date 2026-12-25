using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LmpClient.Network;
using LmpClient.Systems.KerbalSys;
using LmpClient.Systems.Lock;
using LmpClient.Systems.TimeSync;
using LmpClient.Systems.VesselPositionSys;
using LmpClient.Systems.VesselProtoSys;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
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

        private static readonly System.Collections.Concurrent.ConcurrentQueue<string> SentNames = new System.Collections.Concurrent.ConcurrentQueue<string>();

        /// <summary>So many versions of the active vessel at once. The name is the number. Without an argument it answers in which order they left.</summary>
        internal static object Rename(string[] args)
        {
            if (args.Length == 0) return SentNames.ToList();
            while (SentNames.TryDequeue(out _)) { }
            for (var i = 1; i <= int.Parse(args[0]); i++)
            {
                FlightGlobals.ActiveVessel.vesselName = $"Number {i}";
                VesselProtoSystem.Singleton.MessageSender.SendVesselMessage(FlightGlobals.ActiveVessel);
            }
            return null;
        }

        /// <summary>The name in the version of a vessel that this game got last. In the space center KSP goes on showing the old one.</summary>
        internal static object StoredName(string[] args) => FlightGlobals.FindVessel(new Guid(args[0]))?.protoVessel.vesselName;

        [HarmonyPatch(typeof(NetworkSender), nameof(NetworkSender.QueueOutgoingMessage))]
        private static class SendingNames
        {
            private static void Prefix(IMessageBase message)
            {
                if (!(message.Data is VesselProtoMsgData vessel)) return;
                var text = System.Text.Encoding.UTF8.GetString(vessel.Data, 0, Math.Min(vessel.NumBytes, 1000));
                var name = text.Split('\n').FirstOrDefault(l => l.Trim().StartsWith("name = "));
                if (name != null) SentNames.Enqueue(name.Trim().Substring(7));
            }
        }

        [HarmonyPatch(typeof(KerbalSystem), "LoadKerbal")]
        private static class HearingNews
        {
            private static void Prefix(ConfigNode crewNode)
            {
                if (crewNode.GetValue("name") == _hearsOf) Heard.Add(float.Parse(crewNode.GetValue("brave"), System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        /// <summary>KSP only says that a vessel crashed, not where it thought that vessel and ground were.</summary>
        [HarmonyPatch(typeof(Vessel), nameof(Vessel.MurderCrew))]
        private static class Destroyed
        {
            private static void Prefix(Vessel __instance) => Debug.Log($"[Harness]: KSP destroys {__instance.vesselName} {__instance.id}, {__instance.situation}, " +
                $"landed {__instance.Landed}, loaded {__instance.loaded}, packed {__instance.packed}, altitude {__instance.altitude:0.00}, ground {__instance.terrainAltitude:0.00}, " +
                $"above it {__instance.heightFromTerrain:0.00}, orbit {__instance.orbit.altitude:0.00} {__instance.orbitDriver.updateMode}, " +
                $"locks {string.Join(", ", LockSystem.LockQuery.GetAllLocks().Where(l => l.VesselId == __instance.id).Select(l => $"{l.Type} {l.PlayerName}"))}");
        }

        /// <summary>For a moment KSP thinks that this vessel is below the ground, and looks whether it has crashed.</summary>
        internal static object BelowGround(string[] args)
        {
            var vessel = FlightGlobals.FindVessel(new Guid(args[0]));
            VesselPositionSystem.Singleton.RemoveVessel(vessel.id); // before the first position arrives
            vessel.Landed = vessel.Splashed = false;
            vessel.terrainAltitude = vessel.altitude + 10;
            var locks = LockSystem.LockQuery.GetAllLocks().Where(l => l.VesselId == vessel.id).Select(l => l.ToString()).ToList();
            vessel.CheckKill();
            return locks;
        }

        /// <summary>This game says to everybody that a kerbal is dead, as it did by mistake.</summary>
        internal static object SayDead(string[] args)
        {
            var kerbal = HighLogic.CurrentGame.CrewRoster[args[0]];
            KerbalSystem.Singleton.SetKerbalStatusWithoutTriggeringEvent(kerbal, ProtoCrewMember.RosterStatus.Dead);
            KerbalSystem.Singleton.MessageSender.SendKerbal(kerbal);
            return null;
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
