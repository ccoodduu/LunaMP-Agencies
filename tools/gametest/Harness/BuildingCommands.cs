using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using KSP.UI;
using KSP.UI.Screens;
using LmpClient.Systems.KscWalk;
using LmpClient.Systems.Quicksave;
using LmpClient.Systems.Status;
using LmpClient.Systems.VesselRemoveSys;
using LmpCommon.Ksc;
using UnityEngine;
using Upgradeables;
using Object = UnityEngine.Object;

namespace LmpTestHarness
{
    /// <summary>
    /// The buildings at the space center that a kerbal enters on foot.
    /// </summary>
    internal static class BuildingCommands
    {
        private const int Scenery = 1 << 15;

        private static UpgradeableFacility Facility(KscBuilding building) =>
            (UpgradeableFacility)AccessTools.Method(typeof(KscBuildingSystem), "FacilityOf").Invoke(null, new object[] { building });

        private static KscBuilding Named(string name) => (KscBuilding)Enum.Parse(typeof(KscBuilding), name);

        /// <summary>
        /// Who is in which building for this game, what the prompt says, and which window is on the screen.
        /// </summary>
        internal static object State() => new Dictionary<string, object>
        {
            ["here"] = KscBuildingSystem.Singleton.Current.ToString(),
            ["others"] = StatusSystem.Singleton.PlayerStatusList.Values.ToDictionary(p => p.PlayerName, p => p.Building.ToString()),
            ["texts"] = StatusSystem.Singleton.PlayerStatusList.Values.ToDictionary(p => p.PlayerName, p => p.StatusText),
            ["prompts"] = ScreenMessages.Instance.ActiveMessages.Where(m => m.style == ScreenMessageStyle.KERBAL_EVA).Select(m => m.message).ToList(),
            ["said"] = ScreenMessages.Instance.ActiveMessages.Where(m => m.style == ScreenMessageStyle.UPPER_CENTER).Select(m => m.message).ToList(),
            ["screens"] = Screens().Select(s => s.GetType().Name).ToList(),
            ["locks"] = InputLockManager.lockStack.Keys.ToList(),
            ["nearest"] = HighLogic.LoadedSceneIsFlight && FlightGlobals.ActiveVessel ? Nearest(FlightGlobals.ActiveVessel) : null,
            ["fuel"] = HighLogic.LoadedSceneIsFlight && FlightGlobals.ActiveVessel && FlightGlobals.ActiveVessel.isEVA ? FlightGlobals.ActiveVessel.evaController.Fuel : (double?)null,
        };

        private static object Nearest(Vessel vessel) => KscDoors.Buildings.Select(building =>
        {
            var place = Facility(building).transform.InverseTransformPoint(vessel.transform.position);
            return new Dictionary<string, object>
            {
                ["building"] = building.ToString(), ["height"] = Math.Round(place.y, 1),
                ["meters"] = Math.Round(KscDoors.Nearest(building, Facility(building).FacilityLevel, place.x, place.z).Meters, 1),
                ["state"] = vessel.isEVA ? vessel.evaController.fsm.currentStateName : null
            };
        }).OrderBy(d => d["meters"]).First();

        private static IEnumerable<MonoBehaviour> Screens() => new MonoBehaviour[]
        {
            Object.FindObjectOfType<MissionControl>(), Object.FindObjectOfType<AstronautComplex>(), Object.FindObjectOfType<Administration>(),
            Object.FindObjectOfType<RDController>()
        }.Where(s => s);

        /// <summary>
        /// Clicks the exit button of the building. Optional: a vessel whose removal arrives right after that,
        /// when the game is saved and the next scene requested. Unity finishes loading it before the next frame.
        /// </summary>
        internal static object Leave(string[] args)
        {
            var button = HighLogic.LoadedSceneIsEditor ? EditorLogic.fetch.exitBtn
                : HighLogic.LoadedScene == GameScenes.TRACKSTATION ? Object.FindObjectOfType<SpaceTracking>().LeaveBtn
                : Object.FindObjectOfType<MCDespawner>()?.exitButton ?? Object.FindObjectOfType<ACSceneDespawner>()?.exitButton
                    ?? Object.FindObjectOfType<AdministrationSceneDespawner>()?.exitButton ?? Object.FindObjectOfType<RDSceneDespawner>().exitButton;
            button.onClick.Invoke();
            if (args.Length > 0) VesselRemoveSystem.Singleton.KillVessel(new Guid(args[0]), true, "The harness removes it while the scene is loading");
            return null;
        }

        /// <summary>
        /// Puts a craft on the drawing board, and answers how many parts are on it.
        /// </summary>
        internal static object Build(string[] args)
        {
            EditorLogic.LoadShipFromFile(System.IO.Path.Combine(KSPUtil.ApplicationRootPath, "Ships", args[0]));
            return Built();
        }

        internal static object Built() => EditorLogic.fetch.ship.parts.Count;

        /// <summary>
        /// What a game does with the craft on the drawing board when everybody goes back. Answers its file, or null when nothing is saved.
        /// </summary>
        internal static object SaveUnfinished()
        {
            var craft = KscBuildingSystem.Singleton.UnfinishedCraft;
            var began = DateTime.UtcNow.AddSeconds(-1);
            AccessTools.Method(typeof(Homecoming), "SaveUnfinishedCraft").Invoke(null, null);
            var file = $"{ShipConstruction.GetShipsPathFor(HighLogic.SaveFolder, EditorFacility.VAB)}Unfinished {craft?.GetValue("ship")}.craft";
            return craft != null && System.IO.File.GetLastWriteTimeUtc(file) > began
                ? new Dictionary<string, object> { ["file"] = System.IO.Path.GetFileName(file), ["parts"] = ConfigNode.Load(file).GetNodes("PART").Length } : null;
        }

        /// <summary>What all players of an agency share, and a change in one of the windows changes.</summary>
        internal static object Career() => new Dictionary<string, object>
        {
            ["funds"] = Math.Round(Funding.Instance.Funds), ["science"] = Math.Round(ResearchAndDevelopment.Instance.Science, 1),
            ["crew"] = HighLogic.CurrentGame.CrewRoster.Crew.Select(k => k.name).OrderBy(n => n).ToList(),
            ["techs"] = AssetBase.RnDTechTree.GetTreeTechs().Select(t => t.techID)
                .Where(t => ResearchAndDevelopment.GetTechnologyState(t) == RDTech.State.Available).OrderBy(t => t).ToList(),
        };

        /// <summary>Clicks the button to hire the first applicant in the window, and gets the money for it first. Answers who it is.</summary>
        internal static object Hire()
        {
            var window = Object.FindObjectOfType<AstronautComplex>();
            var applicant = window.ScrollListApplicants.GetUilistItemAt(0).GetComponent<CrewListItem>();
            var name = applicant.GetCrewRef().name;
            var roster = HighLogic.CurrentGame.CrewRoster;
            Funding.Instance.AddFunds(GameVariables.Instance.GetRecruitHireCost(roster.GetActiveCrewCount()), TransactionReasons.Cheating);
            AccessTools.Method(typeof(AstronautComplex), "Vbutton").Invoke(window, new object[] { CrewListItem.ButtonTypes.V, applicant });
            if (roster[name].type != ProtoCrewMember.KerbalType.Crew) throw new InvalidOperationException("KSP refused to hire " + name);
            return name;
        }

        /// <summary>Researches the cheapest technology in the window that can be researched, and gets the science for it first. Answers its name and cost.</summary>
        internal static object Study()
        {
            var next = RDController.Instance.nodes.Where(n => !n.IsResearched && n.parents.All(p => p.parent.node.IsResearched)).OrderBy(n => n.tech.scienceCost).First();
            Research(next);
            return new object[] { next.tech.techID, next.tech.scienceCost };
        }

        /// <summary>
        /// The same for the technologies of the given parts and all that come before them. With "earned" as the first word the science has to be there already.
        /// Answers what was new.
        /// </summary>
        internal static object StudyFor(string[] parts)
        {
            var earned = parts[0] == "earned";
            if (earned) parts = parts.Skip(1).ToArray();
            var done = new List<string>();
            void WithParents(RDNode node)
            {
                if (node.IsResearched) return;
                foreach (var parent in node.parents) WithParents(parent.parent.node);
                Research(node, earned);
                done.Add(node.tech.techID);
            }

            foreach (var part in parts)
            {
                var tech = PartLoader.getPartInfoByName(part).TechRequired;
                WithParents(RDController.Instance.nodes.First(n => n.tech.techID == tech));
            }
            return done;
        }

        private static void Research(RDNode node, bool earned = false)
        {
            if (!earned) ResearchAndDevelopment.Instance.AddScience(node.tech.scienceCost + 1, TransactionReasons.Cheating);
            if (node.tech.ResearchTech() != RDTech.OperationResult.Successful) throw new InvalidOperationException("KSP refused " + node.tech.techID);
        }

        internal static object SetLevel(string[] args)
        {
            Facility(Named(args[0])).SetLevel(int.Parse(args[1]));
            return null;
        }

        internal static object Demolish(string[] args)
        {
            var parts = Facility(Named(args[0])).GetComponentsInChildren<DestructibleBuilding>();
            foreach (var part in parts)
            {
                if (args[1] == "repair" && part.IsDestroyed) part.Repair();
                if (args[1] == "destroy") part.Demolish();
            }
            return parts.All(part => part.IsIntact) ? "whole" : parts.Any(part => part.IsDestroyed) ? "ruin" : "changing";
        }

        /// <summary>
        /// Puts the active kerbal the given meters in front of a door, turned to it.
        /// </summary>
        internal static object GoToDoor(string[] args)
        {
            var building = Named(args[0]);
            var meters = args.Length > 2 ? float.Parse(args[2], CultureInfo.InvariantCulture) : 2;
            var place = InFront(Facility(building), Door(building, int.Parse(args[1])), meters, out var direction);
            var vessel = FlightGlobals.ActiveVessel;
            var up = (Vector3)vessel.upAxis;
            var eva = vessel.evaController;
            if (eva.isRagdoll) eva.fsm.RunEvent(eva.On_recover_start);
            eva.stumbleThreshold = float.MaxValue;
            // Some doors have a roof above them.
            if (!Physics.Raycast(place + up * 2.5f, -up, out var ground, 50, Scenery)) throw new InvalidOperationException("No ground there");
            vessel.SetRotation(Quaternion.LookRotation(Vector3.ProjectOnPlane(-direction, up), up));
            Harness.Move(eva, ground.point + up * 0.4f);
            return ground.collider.name;
        }

        private static double[] Door(KscBuilding building, int index)
        {
            var doors = KscDoors.Of(building, Facility(building).FacilityLevel);
            return Enumerable.Range(0, 4).Select(i => doors[index, i]).ToArray();
        }

        /// <summary>
        /// The doors do not say which side is outside. That is where the sky is.
        /// </summary>
        private static Vector3 InFront(UpgradeableFacility facility, double[] door, float meters, out Vector3 direction)
        {
            var up = (Vector3)FlightGlobals.ActiveVessel.upAxis;
            var middle = facility.transform.TransformPoint(new Vector3((float)(door[0] + door[2]) / 2, 0, (float)(door[1] + door[3]) / 2));
            var along = facility.transform.TransformDirection(new Vector3((float)(door[2] - door[0]), 0, (float)(door[3] - door[1]))).normalized;
            var across = Vector3.Cross(along, up).normalized;
            float Roof(Vector3 side) => Enumerable.Range(1, 8).Sum(m => Physics.Raycast(middle + side * m + up * 150, -up, out var hit, 200, Scenery)
                ? Mathf.Max(0, 150 - hit.distance) : 0);
            direction = Roof(across) < Roof(-across) ? across : -across;
            return middle + direction * meters;
        }

        /// <summary>
        /// Walks to every door of a building, and answers how near a kerbal comes to it.
        /// </summary>
        internal static object Doors(string[] args)
        {
            const float height = 0.8f, radius = 0.25f, step = 0.1f, stepUp = 0.25f;
            var building = Named(args[0]);
            var facility = Facility(building);
            var up = (Vector3)FlightGlobals.ActiveVessel.upAxis;
            var doors = KscDoors.Of(building, facility.FacilityLevel);
            var result = new List<object>();
            for (var i = 0; i < doors.GetLength(0); i++)
            {
                // Some doors look at another building, and some have a roof above them.
                var before = InFront(facility, Door(building, i), 1, out var direction) + up * 1.6f;
                var start = Physics.Raycast(before, direction, out var wall, 11, Scenery) ? wall.distance + 0.5f : 12;
                var place = InFront(facility, Door(building, i), start, out _);
                Physics.Raycast(place + up * 2.5f, -up, out var ground, 50, Scenery);
                var feet = ground.point;
                string stoppedBy = null;
                while (stoppedBy == null && Vector3.Dot(place - feet, direction) < start)
                {
                    var next = feet - direction * step;
                    if (!Physics.Raycast(next + up * 1, -up, out ground, 50, Scenery)) stoppedBy = "no ground";
                    else if (Vector3.Dot(ground.point - feet, up) > stepUp) stoppedBy = "step up to " + ground.collider.name;
                    else
                    {
                        var body = Physics.OverlapCapsule(ground.point + up * (stepUp + radius), ground.point + up * (height - radius), radius, Scenery);
                        if (body.Length > 0) stoppedBy = body[0].name;
                        else feet = ground.point;
                    }
                }

                var local = facility.transform.InverseTransformPoint(feet);
                result.Add(new Dictionary<string, object>
                {
                    ["door"] = i, ["meters"] = Math.Round(KscDoors.Nearest(building, facility.FacilityLevel, local.x, local.z).Meters, 2), ["height"] = Math.Round(local.y, 2),
                    ["stoppedBy"] = stoppedBy
                });
            }
            return new Dictionary<string, object> { ["level"] = facility.FacilityLevel, ["scale"] = facility.transform.lossyScale.x, ["doors"] = result };
        }
    }
}
