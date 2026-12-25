using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LmpClient.Localization;
using LmpClient.Systems.Logbook;
using LmpClient.Windows.Logbook;
using LmpCommon.Missions;

namespace LmpTestHarness
{
    /// <summary>
    /// The missions to begin with, as the page shows them, and what KSP says about the ready ships.
    /// </summary>
    internal static class FirstMissionCommands
    {
        private static FirstMissions Missions => LogbookSystem.Singleton.Missions;

        public static object State() => new Dictionary<string, object>
        {
            ["next"] = Missions.Next?.Id.ToString(),
            ["science"] = FirstMission.All.Where(m => Missions.Science(m) != null).ToDictionary(m => m.Id.ToString(), m => (object)Missions.Science(m)),
            ["done"] = FirstMission.All.ToDictionary(m => m.Id.ToString(), m => (object)Enumerable.Range(0, m.Steps.Length).Where(i => Missions.Find(m, i) != null)
                .ToDictionary(i => m.Steps[i].Deed.ToString(), i => (object)Missions.Find(m, i).Players)),
            ["steps"] = FirstMission.All.ToDictionary(m => m.Id.ToString(), m => (object)m.Steps.Select(s => s.Deed.ToString()).ToList()),
            ["missing"] = FirstMission.All.Where(m => m.ReadyShip != null).Select(m => m.ReadyShip).Distinct().ToDictionary(s => s, s => (object)ReadyShips.Missing(s)),
        };

        /// <summary>
        /// set &lt;mission&gt; &lt;step&gt; &lt;true or false&gt; | take &lt;ship&gt; | open &lt;mission&gt; (the page) | how &lt;mission&gt; | plantflag | nameflag
        /// </summary>
        public static object Run(string[] args)
        {
            FirstMission Mission() => FirstMission.Of((MissionId)Enum.Parse(typeof(MissionId), args[1]));
            switch (args[0])
            {
                case "set":
                    Missions.Set(Mission(), int.Parse(args[2]), bool.Parse(args[3]));
                    return null;
                case "take":
                    ReadyShips.Take(args[1]);
                    return null;
                case "plantflag":
                    FlightGlobals.ActiveVessel.evaController.PlantFlag();
                    return null;
                case "nameflag":
                    // The last button of the window that asks for the name. Before that KSP does not call the flag planted. The window is there when the kerbal has finished.
                    var window = FlightGlobals.VesselsLoaded.SelectMany(v => v.FindPartModulesImplementing<FlagSite>())
                        .Select(f => Traverse.Create(f).Field("SiteRenameDialog").GetValue<PopupDialog>()).FirstOrDefault(d => d != null);
                    if (window == null) return false;
                    window.dialogToDisplay.Options.OfType<DialogGUIButton>().Last().OptionSelected();
                    return true;
                case "how":
                    return Enumerable.Range(0, Mission().Steps.Length).Select(i => FirstMissions.How(Mission(), i)).ToList();
                case "open":
                    AccessTools.Field(typeof(LogbookWindow), "_showsMissions").SetValue(null, true);
                    AccessTools.Method(AccessTools.TypeByName("LmpClient.Windows.Logbook.MissionsPage"), "Open").Invoke(null, new object[] { Mission().Id });
                    LogbookWindow.Singleton.Display = true;
                    return LocalizationContainer.FirstMissionText.Of(Mission().Id);
                default:
                    throw new ArgumentException(args[0]);
            }
        }

        /// <summary>
        /// How much of each side of the parts is in the wind (+X, -X, front, back, +Z, -Z in square meters), of which the first is all of it, and what hangs on its nodes
        /// </summary>
        public static object Cubes() => FlightGlobals.ActiveVessel.parts.Select(p => new Dictionary<string, object>
        {
            ["part"] = p.partInfo.name, ["area"] = p.DragCubes.WeightedArea.Select(a => Math.Round(a, 2)).ToArray(), ["inWind"] = p.DragCubes.AreaOccluded.Select(a => Math.Round(a, 2)).ToArray(),
            ["cubes"] = p.DragCubes.Cubes.Count, ["model"] = p.dragModel.ToString(),
            ["nodes"] = p.attachNodes.ToDictionary(n => n.id, n => (object)(n.attachedPart ? n.attachedPart.partInfo.name : null)),
        }).ToList();

        /// <summary>
        /// The modules that KSP's editor writes into the file of its craft, part by part
        /// </summary>
        public static object Modules() => EditorLogic.fetch.ship.SaveShip().GetNodes("PART")
            .Select(p => new Dictionary<string, object> { ["part"] = p.GetValue("part"), ["modules"] = p.GetNodes("MODULE").Select(m => m.GetValue("name")).ToList() }).ToList();

        /// <summary>
        /// KSP's own numbers of the craft in the editor or of the active vessel
        /// </summary>
        public static object Ship()
        {
            var inEditor = HighLogic.LoadedSceneIsEditor;
            var vessel = inEditor ? null : FlightGlobals.ActiveVessel;
            var parts = inEditor ? EditorLogic.fetch.ship.parts : vessel.parts;
            var speeds = inEditor ? EditorLogic.fetch.ship.vesselDeltaV : vessel.VesselDeltaV;
            IEnumerable<T> All<T>() where T : PartModule => parts.SelectMany(p => p.FindModulesImplementing<T>());
            return new Dictionary<string, object>
            {
                ["name"] = inEditor ? EditorLogic.fetch.shipNameField.text : vessel.vesselName,
                ["description"] = inEditor ? EditorLogic.fetch.shipDescriptionField.text : null,
                ["type"] = inEditor ? null : vessel.vesselType.ToString(),
                ["parts"] = parts.Count,
                ["tons"] = Math.Round(parts.Sum(p => p.mass + p.GetResourceMass()), 2),
                ["seats"] = parts.Sum(p => p.CrewCapacity),
                ["ready"] = speeds != null && speeds.IsReady && !speeds.SimulationRunning,
                ["speed"] = speeds == null ? 0 : Math.Round(speeds.TotalDeltaVVac),
                ["stages"] = speeds?.OperatingStageInfo.OrderByDescending(s => s.stage).Select(s => new Dictionary<string, object>
                {
                    ["stage"] = s.stage, ["speed"] = Math.Round(s.deltaVinVac), ["weightAtSea"] = Math.Round(s.TWRASL, 2), ["weightInSpace"] = Math.Round(s.TWRVac, 2),
                    ["seconds"] = Math.Round(s.stageBurnTime),
                }).ToList(),
                ["order"] = parts.Where(p => p.hasStagingIcon).GroupBy(p => p.inverseStage).OrderByDescending(g => g.Key)
                    .Select(g => $"{g.Key}: {string.Join(", ", g.Select(p => p.partInfo.name).GroupBy(n => n).Select(n => n.Count() > 1 ? $"{n.Count()} {n.Key}" : n.Key).ToArray())}").ToList(),
                ["torque"] = All<ModuleReactionWheel>().Sum(w => w.PitchTorque),
                ["fins"] = All<ModuleControlSurface>().Count(),
                ["gimbals"] = All<ModuleGimbal>().Count(),
                ["chutes"] = All<ModuleParachute>().Count(),
                ["electricity"] = parts.Sum(p => p.Resources.Where(r => r.resourceName == "ElectricCharge").Sum(r => r.amount)),
                ["unattached"] = parts.Count(p => p.parent == null) - 1,
            };
        }
    }
}
