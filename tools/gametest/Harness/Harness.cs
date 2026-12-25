using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using LmpClient;
using LmpClient.Network;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.Status;
using LmpClient.VesselUtilities;
using LmpCommon.Enums;
using Newtonsoft.Json;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// Test-only plugin. gametest.py writes "&lt;seq&gt; &lt;verb&gt; [args]" to harness/command.txt; the command runs on the main
    /// thread and answers in harness/reply_&lt;seq&gt;.json.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class Harness : MonoBehaviour
    {
        private static readonly string Dir = Path.Combine(KSPUtil.ApplicationRootPath, "harness");
        private static readonly Dictionary<KeyBinding, (int FirstFrame, float Until)> Held = new Dictionary<KeyBinding, (int, float)>();
        private readonly Verbs _verbs = new Verbs();
        private static readonly bool OnlyScreenshots = Environment.GetEnvironmentVariable("HARNESS_ONLY_SCREENSHOTS") == "1";
        private static readonly int ShotWidth = int.Parse(Environment.GetEnvironmentVariable("HARNESS_SHOT_WIDTH") ?? "1280");
        private float _nextPoll;

        public void Awake()
        {
            DontDestroyOnLoad(this);
            Application.runInBackground = true;
            Directory.CreateDirectory(Dir);

            _verbs["status"] = _ => Status();
            _verbs["dump"] = _ => Dump();
            _verbs["connect"] = Connect;
            _verbs["disconnect"] = _ => { MainSystem.Singleton.DisconnectFromGame(); return null; };
            _verbs["scene"] = LoadScene;
            _verbs["assemblies"] = AssemblyCommands.ListWhileMaking;
            _verbs["speed"] = SpeedCommands.Run;
            _verbs["partspeed"] = SpeedCommands.SpeedOfParts;
            _verbs["localgame"] = _ => { Held.Clear(); return SpeedCommands.StartLocalGame(); };
            _verbs["boardatend"] = a => { BoardAtEnd(bool.Parse(a[0])); return null; };
            _verbs["patches"] = _ => PatchCommands.Shared();
            _verbs["patchowners"] = _ => PatchCommands.Owners();
            _verbs["stopcalculations"] = _ => ThreadCommands.StopCalculations();
            _verbs["launch"] = Launch;
            _verbs["crewhome"] = _ => { SendCrewHome(); return null; };
            _verbs["lose"] = a => { HighLogic.CurrentGame.CrewRoster[a[0]].StartRespawnPeriod(); return null; };
            _verbs["eva"] = Eva;
            _verbs["stand"] = Stand;
            _verbs["steep"] = SteepContact.Start;
            _verbs["ground"] = Ground;
            _verbs["gravity"] = Gravity;
            _verbs["bubble"] = a => { SettingsSystem.ServerSettings.SafetyBubbleDistance = float.Parse(a[0], System.Globalization.CultureInfo.InvariantCulture); return null; };
            _verbs["skydiver"] = Skydiver;
            _verbs["parachute"] = Parachute;
            _verbs["recover"] = VesselCommands.Recover;
            _verbs["chute"] = VesselCommands.Chute;
            _verbs["packforeign"] = VesselCommands.PackForeign;
            _verbs["skills"] = args => HighLogic.CurrentGame.Parameters.CustomParams<GameParameters.AdvancedParams>().EnableKerbalExperience = bool.Parse(args[0]);
            _verbs["sea"] = _ => Sea();
            _verbs["ladderend"] = _ => LadderEnd();
            _verbs["stumble"] = _ => { var eva = FlightGlobals.ActiveVessel.evaController; eva.fsm.RunEvent(eva.On_stumble); return null; };
            _verbs["track"] = MotionRecorder.Track;
            _verbs["tracked"] = _ => MotionRecorder.Tracked();
            _verbs["planet"] = _ => new[] { FlightGlobals.GetHomeBody().directRotAngle, FlightGlobals.GetHomeBody().rotationPeriod };
            _verbs["cruise"] = MotionRecorder.Cruise;
            _verbs["freeze"] = MotionRecorder.Freeze;
            _verbs["record"] = _ => { EvaRecorder.Clear(); return null; };
            _verbs["recorded"] = _ => EvaRecorder.Changes;
            _verbs["ignite"] = Ignite;
            _verbs["find"] = a => FindObjectsOfType<MonoBehaviour>().Where(m => m.GetType().Name.Contains(a[0]))
                .Select(m => m.GetType().FullName + " on " + m.transform.root.name + "/" + m.name).Distinct().ToList();
            _verbs["hold"] = Hold;
            _verbs["lasthold"] = _ => _lastHold;
            _verbs["switch"] = a =>
            {
                var vessel = FlightGlobals.Vessels.First(v => v.id == new Guid(a[0]));
                if (a.Length == 1) return FlightGlobals.SetActiveVessel(vessel);
                FlightGlobals.ForceSetActiveVessel(vessel);
                return true;
            };
            _verbs["flightview"] = _ => { CameraManager.Instance.SetCameraFlight(); return null; };
            _verbs["iva"] = _ => CameraManager.Instance.SetCameraIVA();
            _verbs["nextkerbal"] = _ => AboardCommands.NextKerbal();
            _verbs["orbit"] = VesselCommands.Orbit;
            _verbs["orbitmun"] = VesselCommands.OrbitMun;
            _verbs["frommun"] = VesselCommands.FromMun;
            _verbs["abovepad"] = VesselCommands.AbovePad;
            _verbs["stage"] = _ => { KSP.UI.Screens.StageManager.ActivateNextStage(); return FlightGlobals.ActiveVessel.currentStage; };
            _verbs["escape"] = _ => VesselCommands.Escape();
            _verbs["fall"] = _ => VesselCommands.Fall();
            _verbs["terminate"] = VesselCommands.Terminate;
            _verbs["rendezvous"] = VesselCommands.Rendezvous;
            _verbs["lineup"] = VesselCommands.LineUp;
            _verbs["approach"] = VesselCommands.Approach;
            _verbs["portgap"] = VesselCommands.PortGap;
            _verbs["undock"] = VesselCommands.Undock;
            _verbs["retreat"] = VesselCommands.Retreat;
            _verbs["ahead"] = VesselCommands.Ahead;
            _verbs["sink"] = VesselCommands.Sink;
            _verbs["raise"] = VesselCommands.Raise;
            _verbs["above"] = VesselCommands.Above;
            _verbs["crash"] = VesselCommands.Crash;
            _verbs["distance"] = VesselCommands.Distance;
            _verbs["distances"] = _ => VesselCommands.Distances();
            _verbs["ports"] = _ => VesselCommands.Ports();
            _verbs["pullports"] = VesselCommands.PullPortsApart;
            _verbs["forces"] = VesselCommands.Forces;
            _verbs["debris"] = _ => FlightGlobals.Vessels.Where(v => v.vesselType == VesselType.Debris)
                .ToDictionary(v => v.id.ToString(), v => v.loaded ? v.parts.Count : v.protoVessel.protoPartSnapshots.Count);
            _verbs["resend"] = VesselCommands.Resend;
            _verbs["claws"] = _ => ClawCommands.States();
            _verbs["arm"] = _ => ClawCommands.Arm();
            _verbs["lineupclaw"] = ClawCommands.LineUp;
            _verbs["grab"] = ClawCommands.Grab;
            _verbs["release"] = ClawCommands.Release;
            _verbs["transfer"] = VesselCommands.Transfer;
            _verbs["fly"] = VesselCommands.Fly;
            _verbs["toggle"] = VesselCommands.Toggle;
            _verbs["openfairings"] = VesselCommands.OpenFairings;
            _verbs["sitdown"] = VesselCommands.Board;
            _verbs["leaveseat"] = VesselCommands.LeaveSeat;
            _verbs["seated"] = _ => VesselCommands.Seated();
            _verbs["situation"] = a => VesselCommands.Find(a[0]).situation = (Vessel.Situations)Enum.Parse(typeof(Vessel.Situations), a[1]);
            _verbs["type"] = a => VesselCommands.Find(a[0]).vesselType = (VesselType)Enum.Parse(typeof(VesselType), a[1]);
            _verbs["rate"] = ClockCommands.Rate;
            _verbs["warpto"] = ClockCommands.WarpTo;
            _verbs["clock"] = _ => ClockCommands.Clock();
            _verbs["behind"] = ClockCommands.Behind;
            _verbs["hang"] = ClockCommands.Hang;
            _verbs["slow"] = ClockCommands.Slow;
            _verbs["goback"] = GoBackCommands.Run;
            _verbs["acceptdocking"] = AgencyCommands.AcceptDocking;
            _verbs["losepermission"] = DockingFaults.LosePermission;
            _verbs["breakoff"] = DockingFaults.BreakOff;
            _verbs["wasrefused"] = _ => DockingFaults.WasRefused();
            _verbs["oldcopy"] = DockingFaults.OldCopy;
            _verbs["lateanswer"] = DockingFaults.LateAnswer;
            _verbs["pilot"] = a => LockSystem.LockQuery.GetControlLockOwner(new Guid(a[0]));
            _verbs["dockingfault"] = DockingFaults.Waiting;
            _verbs["deaf"] = SlowNews.Deaf;
            _verbs["freeiva"] = FreeIvaCommands.Run;
            _verbs["researchall"] = _ => { ResearchAndDevelopment.Instance.CheatTechnology(); return null; };
            _verbs["losepart"] = AtOnceCommands.LosePart;
            _verbs["breakup"] = AtOnceCommands.BreakUp;
            _verbs["explodeandsave"] = AtOnceCommands.ExplodeAndSave;
            _verbs["standupandsitdown"] = AtOnceCommands.StandUpAndSitDown;
            _verbs["walkas"] = AtOnceCommands.WalkAs;
            _verbs["latecouplings"] = SlowNews.SlowCouplings;
            _verbs["latelocks"] = SlowNews.SlowLocks;
            _verbs["latesplits"] = AtOnceCommands.LateSplits;
            _verbs["standstill"] = AtOnceCommands.StandStill;
            _verbs["park"] = _ => { FlightGlobals.ActiveVessel.ActionGroups.SetGroup(KSPActionGroup.Brakes, true); return null; };
            _verbs["wrongwalker"] = AtOnceCommands.WrongWalker;
            _verbs["mun"] = AtOnceCommands.Mun;
            _verbs["walk"] = _ => { Lmp("KscWalk.KscWalkSystem", "StartWalk"); return null; };
            _verbs["rover"] = _ => { Lmp("KscWalk.KscRover", "Bring"); return null; };
            _verbs["gestures"] = _ => ((System.Collections.IEnumerable)AccessTools.Field(AccessTools.TypeByName("LmpClient.Systems.VesselEvaSys.Gestures"), "All").GetValue(null))
                .Cast<object>().Select(gesture => Traverse.Create(gesture).Property("Value").GetValue()).ToList();
            _verbs["gesture"] = a => { Lmp("VesselEvaSys.Gestures", "Play", a[0]); return null; };
            _verbs["window"] = a => { MainSystem.ToolbarShowGui = bool.Parse(a[0]); return null; };
            _verbs["look"] = Look;
            _verbs["aboard"] = _ => AboardCommands.Aboard();
            _verbs["control"] = AboardCommands.Control;
            _verbs["flyalong"] = RideCommands.Run;
            _verbs["rides"] = _ => RideCommands.State();
            _verbs["tohatch"] = AboardCommands.ToHatch;
            _verbs["menu"] = RoleCommands.Menu;
            _verbs["upgradeall"] = AgencyCommands.UpgradeBuildings;
            _verbs["upgrade"] = UpgradeCommands.Upgrade;
            _verbs["levelof"] = UpgradeCommands.Level;
            _verbs["settank"] = RoleCommands.SetTank;
            _verbs["restage"] = RoleCommands.Restage;
            _verbs["ship"] = _ => RoleCommands.State();
            _verbs["board"] = AboardCommands.Board;
            _verbs["experiment"] = _ => AboardCommands.Experiment();
            _verbs["stow"] = AboardCommands.Stow;
            _verbs["cargo"] = AboardCommands.Cargo;
            _verbs["plan"] = AboardCommands.Plan;
            _verbs["namesake"] = AboardCommands.Namesake;
            _verbs["seat"] = AboardCommands.Seat;
            _verbs["decouple"] = AboardCommands.Decouple;
            _verbs["rebuild"] = _ => AboardCommands.Rebuild();
            _verbs["follow"] = PassageRecorder.Follow;
            _verbs["followed"] = _ => PassageRecorder.Followed();
            _verbs["agency"] = _ => AgencyCommands.State();
            _verbs["coowner"] = AgencyCommands.AddCoOwner;
            _verbs["share"] = AgencyCommands.ShareCraft;
            _verbs["agencysend"] = AgencyCommands.Send;
            _verbs["acceptcontract"] = _ => AgencyCommands.AcceptContract();
            _verbs["paid"] = _ => MilestoneCommands.Paid();
            _verbs["milestones"] = _ => MilestoneCommands.Known();
            _verbs["revert"] = RevertCommands.Press;
            _verbs["forgeteditor"] = _ => RevertCommands.ForgetEditor();
            _verbs["reverts"] = _ => RevertCommands.Offered();
            _verbs["clicksite"] = AgencyCommands.ClickLaunchSite;
            _verbs["createagency"] = AgencyCommands.Create;
            _verbs["joinagency"] = AgencyCommands.Join;
            _verbs["acceptjoin"] = _ => AgencyCommands.AcceptJoin();
            _verbs["editor"] = DlcCommands.Editor;
            EditorCommands.Register(_verbs);
            KkCommands.Register(_verbs);
            _verbs["click"] = a => MouseCommands.Click(this, string.Join(" ", a));
            _verbs["clicked"] = _ => MouseCommands.State;
            _verbs["draw"] = a => { OnlyWindows.Draw(bool.Parse(a[0])); return null; };
            _verbs["dockanswers"] = _ => AgencyCommands.DockAnswers();
            _verbs["drag"] = a => MouseCommands.Drag(this, a);
            _verbs["hold_keys"] = a => MouseCommands.Hold(this, a[0], float.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture));
            _verbs["held"] = _ => MouseCommands.Held;
            _verbs["type_keys"] = a => MouseCommands.Type(this, a[0]);
            _verbs["hiddenparts"] = _ => DlcCommands.HiddenParts();
            _verbs["refusedparts"] = _ => DlcCommands.RefusedParts();
            _verbs["maneuver"] = PlanCommands.Plan;
            _verbs["plans"] = _ => PlanCommands.State();
            _verbs["map"] = PlanCommands.Map;
            _verbs["target"] = PlanCommands.Target;
            _verbs["marker"] = MarkerCommands.Marker;
            _verbs["markers"] = _ => MarkerCommands.State();
            _verbs["openwindow"] = OpenWindow;
            _verbs["language"] = LanguageCommands.Run;
            _verbs["tour"] = TourCommands.Run;
            _verbs["flight_report"] = MissionCommands.Report;
            _verbs["missions"] = _ => FirstMissionCommands.State();
            _verbs["mission"] = FirstMissionCommands.Run;
            _verbs["reports"] = _ => ScienceCommands.State();
            _verbs["planway"] = Planner.Plan;
            _verbs["presskey"] = ScienceCommands.PressKey;
            _verbs["evareport"] = _ => ScienceCommands.MakeReport();
            _verbs["keepreport"] = _ => ScienceCommands.Keep();
            _verbs["shipnumbers"] = _ => FirstMissionCommands.Ship();
            _verbs["cubes"] = _ => FirstMissionCommands.Cubes();
            _verbs["shipmodules"] = _ => FirstMissionCommands.Modules();
            _verbs["autopilot"] = Autopilot.Run;
            _verbs["flown"] = _ => Autopilot.State();
            _verbs["flights"] = _ => MissionCommands.Flights();
            _verbs["throttle"] = MissionCommands.Throttle;
            _verbs["drain"] = MissionCommands.Drain;
            _verbs["logbook"] = _ => LogbookCommands.State();
            _verbs["goal"] = LogbookCommands.Goal;
            _verbs["logbookwindow"] = LogbookCommands.Window;
            _verbs["explode"] = _ => { foreach (var part in FlightGlobals.ActiveVessel.parts.ToList()) part.explode(); return null; };
#if STEAM
            _verbs["steam"] = SteamCommands.Run;
            _verbs["host"] = HostCommands.Run;
            _verbs["buildings"] = _ => BuildingCommands.State();
            _verbs["leavebuilding"] = BuildingCommands.Leave;
            _verbs["build"] = BuildingCommands.Build;
            _verbs["built"] = _ => BuildingCommands.Built();
            _verbs["buildinglevel"] = BuildingCommands.SetLevel;
            _verbs["demolish"] = BuildingCommands.Demolish;
            _verbs["saveunfinished"] = _ => BuildingCommands.SaveUnfinished();
            _verbs["careerofall"] = _ => BuildingCommands.Career();
            _verbs["hire"] = _ => BuildingCommands.Hire();
            _verbs["study"] = _ => BuildingCommands.Study();
            _verbs["studyfor"] = BuildingCommands.StudyFor;
            _verbs["openadministration"] = _ => { GameEvents.onGUIAdministrationFacilitySpawn.Fire(); return null; };
            _verbs["openastronauts"] = _ => { GameEvents.onGUIAstronautComplexSpawn.Fire(); return null; };
            _verbs["openresearch"] = _ => { GameEvents.onGUIRnDComplexSpawn.Fire(); return null; };
            _verbs["godoor"] = BuildingCommands.GoToDoor;
            _verbs["doors"] = BuildingCommands.Doors;
            _verbs["update"] = UpdateCommands.Run;
            _verbs["report"] = ReportCommands.Run;
#endif
#if VOICE
            _verbs["voice"] = VoiceCommands.Run;
#endif
            _verbs["shot"] = Shot;
            _verbs["screen"] = Screenshot;
            _verbs["world"] = _ => PlayCommands.World();
            _verbs["hearnews"] = PlayCommands.HearNews;
            _verbs["tellnews"] = PlayCommands.TellNews;
            _verbs["rename"] = PlayCommands.Rename;
            _verbs["storedname"] = PlayCommands.StoredName;
            _verbs["belowground"] = PlayCommands.BelowGround;
            _verbs["saydead"] = PlayCommands.SayDead;
            _verbs["leavewithnews"] = _ => PlayCommands.LeaveWithNews();
            _verbs["beginstrategy"] = _ => PlayCommands.BeginStrategy();
            _verbs["experimentalpart"] = PlayCommands.ExperimentalPart;
            _verbs["keepcrew"] = a => { PlayCommands.CrewIsNotSentHome = bool.Parse(a[0]); return null; };
            _verbs["quit"] = _ => { Application.Quit(); return null; };

            // On a CPU one frame takes seconds. The game itself keeps its speed when only screenshots are drawn.
            if (OnlyScreenshots)
            {
                UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = int.MaxValue;
                GameEvents.onLevelWasLoaded.Add(_ => StartCoroutine(DrawFirstFrame()));
            }

            new HarmonyLib.Harmony("LmpTestHarness").PatchAll(typeof(Harness).Assembly);
        }

        /// <summary>
        /// KSP begins every scene with the highest level of all buildings, and corrects that at the end of the first frame that is drawn. Without
        /// one, a rocket stood on a launch pad that sank by 5 m as soon as a picture was taken.
        /// </summary>
        private static System.Collections.IEnumerator DrawFirstFrame()
        {
            if (OnlyWindows.AreDrawn) yield break;
            UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = 1;
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            if (!OnlyWindows.AreDrawn) UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = int.MaxValue;
        }

        public void FixedUpdate()
        {
            MotionRecorder.Record();
            Autopilot.FixedUpdate();
        }

        public System.Collections.IEnumerator Start()
        {
            while (true)
            {
                yield return new WaitForFixedUpdate();
                MotionRecorder.Steer();
                Watches.Approach();
            }
        }

        public void Update()
        {
            EvaRecorder.Record();
            SlowNews.Update();
            RideCommands.Update();
            OnlyWindows.Update();
            ClockCommands.HangIfAsked();
#if VOICE
            VoiceCommands.CountFrame();
#endif
#if STEAM
            SteamCommands.StartFromEnvironment();
            HostCommands.Watch();
            ReportCommands.Watch();
#endif
            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + 0.1f;

            var file = Path.Combine(Dir, "command.txt");
            if (!File.Exists(file)) return;
            string[] words;
            try
            {
                words = File.ReadAllText(file).Split(new[] { '\t' }, StringSplitOptions.RemoveEmptyEntries);
                File.Delete(file);
            }
            catch (IOException) { return; }

            if (!Questions.Contains(words[1])) Debug.Log("[Harness]: does " + string.Join(" ", words.Skip(1).ToArray()));
            var reply = new Dictionary<string, object>();
            try
            {
                reply["result"] = _verbs[words[1]](words.Skip(2).ToArray());
                reply["ok"] = true;
            }
            catch (Exception e)
            {
                reply["ok"] = false;
                reply["error"] = e.ToString();
            }

            var target = Path.Combine(Dir, $"reply_{words[0]}.json");
            File.WriteAllText(target + ".tmp", JsonConvert.SerializeObject(reply));
            File.Move(target + ".tmp", target);
        }

        /// <summary>The script asks these again and again, so the log does not tell when.</summary>
        private static readonly HashSet<string> Questions = new HashSet<string> { "dump", "status", "clock", "ports", "seated", "distance", "distances",
            "tracked", "aboard", "rides", "agency", "ground", "logbook", "freeiva", "acceptdocking", "world" };

        private static Dictionary<string, object> Status() => new Dictionary<string, object>
        {
            ["scene"] = HighLogic.LoadedScene.ToString(),
            ["sceneAge"] = Time.timeSinceLevelLoad,
            ["lmp"] = MainSystem.NetworkState.ToString(),
            ["lmpStatus"] = MainSystem.Singleton.Status,
            ["flightReady"] = HighLogic.LoadedSceneIsFlight && FlightGlobals.ready,
            ["activeVessel"] = HighLogic.LoadedSceneIsFlight ? FlightGlobals.ActiveVessel?.vesselName : null,
            ["ut"] = HighLogic.CurrentGame != null && Planetarium.fetch != null ? Planetarium.GetUniversalTime() : 0,
            ["spectating"] = VesselCommon.IsSpectating,
            ["camera"] = HighLogic.LoadedSceneIsFlight ? CameraManager.Instance?.currentCameraMode.ToString() : null,
            ["players"] = MainSystem.NetworkState >= ClientState.Running
                ? StatusSystem.Singleton.PlayerStatusList.Keys.OrderBy(n => n).ToList()
                : new List<string>(),
        };

        private static object Dump()
        {
            var dump = Status();
            dump["vessels"] = HighLogic.LoadedSceneIsFlight || HighLogic.LoadedScene == GameScenes.TRACKSTATION
                ? FlightGlobals.Vessels.Where(v => v != null && v.vesselType < VesselType.Flag && v.vesselType > VesselType.SpaceObject).Select(Describe).ToList()
                : null;
            return dump;
        }

        private static object Describe(Vessel vessel)
        {
            var info = new Dictionary<string, object>
            {
                ["id"] = vessel.id,
                ["name"] = vessel.vesselName,
                ["type"] = vessel.vesselType.ToString(),
                ["active"] = vessel == FlightGlobals.ActiveVessel,
                ["dead"] = vessel.state == Vessel.State.DEAD, // KSP keeps the active one until the scene ends
                ["loaded"] = vessel.loaded,
                ["packed"] = vessel.packed,
                ["parachutes"] = vessel.loaded ? vessel.FindPartModulesImplementing<ModuleParachute>().Select(VesselCommands.ParachuteState).ToList() : null,
                ["situation"] = vessel.situation.ToString(),
                ["body"] = vessel.mainBody.name,
                ["lat"] = vessel.latitude,
                ["lon"] = vessel.longitude,
                ["alt"] = vessel.altitude,
                ["srfSpeed"] = vessel.srfSpeed,
                ["orbitMode"] = vessel.orbitDriver.updateMode.ToString(),
                ["sas"] = vessel.ActionGroups[KSPActionGroup.SAS],
                ["turns"] = vessel.angularVelocity.magnitude * Mathf.Rad2Deg,
                ["rotation"] = new[] { vessel.srfRelRotation.x, vessel.srfRelRotation.y, vessel.srfRelRotation.z, vessel.srfRelRotation.w },
                ["parts"] = vessel.loaded ? vessel.parts.Count : vessel.protoVessel?.protoPartSnapshots.Count,
                ["seats"] = VesselCommands.Seats(vessel),
                ["crew"] = vessel.GetVesselCrew().Select(c => c.name).ToList(),
                ["control"] = LockSystem.LockQuery.GetControlLockOwner(vessel.id),
                ["update"] = LockSystem.LockQuery.GetUpdateLockOwner(vessel.id),
                ["lights"] = vessel.ActionGroups[KSPActionGroup.Light],
                ["ports"] = !vessel.loaded ? null : VesselCommands.PortsOf(vessel),
            };

            info["tag"] = vessel.loaded ? NameTag(vessel) : null;
            info["breakableJoints"] = !vessel.loaded || vessel.packed ? (int?)null
                : vessel.parts.Count(p => p.attachJoint && p.attachJoint.Joint && !float.IsInfinity(p.attachJoint.Joint.breakForce));
            info["engines"] = !vessel.loaded ? null : vessel.FindPartModulesImplementing<ModuleEngines>()
                .Select(e => new Dictionary<string, object> { ["ignited"] = e.EngineIgnited, ["throttle"] = e.currentThrottle }).ToList();

            info["visible"] = AgencyCommands.CanSee(vessel);
            info["fairings"] = VesselCommands.Fairings(vessel);

            var eva = vessel.loaded ? vessel.FindPartModuleImplementing<KerbalEVA>() : null;
            if (eva != null) info["eva"] = EvaRecorder.Describe(eva);

            return info;
        }

        /// <summary>
        /// Calls LMP by name, because the harness also runs with plain LunaMultiplayer, which does not have all of it.
        /// </summary>
        private static object Lmp(string type, string method, params object[] args)
        {
            var target = AccessTools.TypeByName("LmpClient.Systems." + type);
            return target == null ? null : AccessTools.Method(target, method).Invoke(AccessTools.Property(target, "Singleton")?.GetValue(null, null), args);
        }

        private static object NameTag(Vessel vessel)
        {
            var tag = new object[] { vessel, null, null };
            if (!(Lmp("Label.PlayerNameTags", "AreShown") is true) || !(Lmp("Label.PlayerNameTags", "TryGetTag", tag) is true)) return null;
            var position = (Vector2)tag[2];
            return new Dictionary<string, object> { ["player"] = tag[1], ["x"] = position.x, ["y"] = position.y, ["text"] = Lmp("Label.PlayerNameTags", "TextOf", vessel, tag[1]) };
        }

        /// <summary>
        /// Saves like KSP's buttons do. The next scene loads the saved game, so without it old vessels come back, and kerbals are where they were.
        /// </summary>
        internal static object LoadScene(string[] args)
        {
            Held.Clear(); // KSP takes a kerbal aboard when the key is let go, and would do so with the next one
            if (HighLogic.LoadedSceneIsFlight) AccessTools.Method(typeof(FlightGlobals), "ClearpersistentIdDictionaries").Invoke(null, null);
            if (HighLogic.LoadedSceneIsGame)
            {
                GamePersistence.SaveGame(HighLogic.CurrentGame.Updated(), "persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            }

            HighLogic.LoadScene((GameScenes)Enum.Parse(typeof(GameScenes), args[0]));
            return null;
        }

        private static object Connect(string[] args)
        {
            BeAnotherPerson();
            NetworkConnection.ConnectToServer(args[0], int.Parse(args[1]), args.Length > 2 ? args[2] : "");
            return null;
        }

        /// <summary>
        /// Both players run on one machine, so LMP would take them for the same person and give them one agency.
        /// </summary>
        internal static void BeAnotherPerson() => AccessTools.PropertySetter(typeof(MainSystem), nameof(MainSystem.UniqueIdentifier))
            .Invoke(null, new object[] { "gametest-" + SettingsSystem.CurrentSettings.PlayerName });

        private static object Launch(string[] args)
        {
            var craft = Path.Combine(KSPUtil.ApplicationRootPath, "Ships", args[0]);
            var site = args.Length > 1 ? args[1] : "LaunchPad";
            foreach (var old in ShipConstruction.FindVesselsLandedAt(HighLogic.CurrentGame.flightState, site))
                ShipConstruction.RecoverVesselFromFlight(old, HighLogic.CurrentGame.flightState, true);
            if (SettingsSystem.ServerSettings.AgencyTooling) craft = Upgraded(craft);
            var manifest = Crew(craft);
            if (args.Length > 2 && int.TryParse(args[2], out var crew)) AboardCommands.FillSeats(manifest, crew);
            else if (args.Length > 2) DlcCommands.Pocket(manifest, args[2]);
            FlightDriver.LaunchSiteName = null;
            FlightDriver.StartWithNewLaunch(craft, HighLogic.CurrentGame.flagURL, site, manifest);
            // With this economy KSP launches a moment later, when the server has confirmed the price.
            if (FlightDriver.LaunchSiteName != site && !SettingsSystem.ServerSettings.AgencyTooling) throw new InvalidOperationException("The launch was refused: " +
                string.Join(" / ", ScreenMessages.Instance.ActiveMessages.Select(m => m.message).ToArray()));
            return manifest.GetAllCrew(false).Select(c => c.name).ToList();
        }

        /// <summary>
        /// KSP's window for a launch replaces outdated parts in the file first. The server compares the names with the price list.
        /// </summary>
        private static string Upgraded(string craft)
        {
            var upgraded = Path.Combine(KSPUtil.ApplicationRootPath, "saves", HighLogic.SaveFolder, Path.GetFileName(craft));
            KSPUpgradePipeline.Process(ConfigNode.Load(craft), craft, SaveUpgradePipeline.LoadContext.Craft, node => node.Save(upgraded),
                (option, node) => throw new InvalidOperationException("KSP cannot upgrade the craft"));
            return upgraded;
        }

        internal static VesselCrewManifest Crew(string craft)
        {
            SendCrewHome();
            return HighLogic.CurrentGame.CrewRoster.DefaultCrewForVessel(ConfigNode.Load(craft), null, true, false);
        }

        /// <summary>
        /// The crew of a vessel that an admin removes stays assigned, so the next craft would launch empty and nobody could walk around.
        /// </summary>
        private static void SendCrewHome()
        {
            if (PlayCommands.CrewIsNotSentHome) return;
            var aboard = HighLogic.CurrentGame.flightState.protoVessels.SelectMany(v => v.GetVesselCrew()).Select(c => c.name).ToList();
            foreach (var kerbal in HighLogic.CurrentGame.CrewRoster.Crew.Where(c => !aboard.Contains(c.name)))
                kerbal.rosterStatus = ProtoCrewMember.RosterStatus.Available;
        }

        /// <summary>
        /// Sends the first kerbal with a hatch outside, or the given one
        /// </summary>
        private static object Eva(string[] args)
        {
            var part = FlightGlobals.ActiveVessel.parts.First(p => p.airlock != null && p.protoModuleCrew.Any(k => args.Length == 0 || k.name == args[0]));
            // As KSP's button does. The camera inside hangs on the body, which is gone after this.
            if (CameraManager.Instance.currentCameraMode == CameraManager.CameraMode.IVA) CameraManager.Instance.SetCameraFlight();
            var eva = FlightEVA.fetch.spawnEVA(args.Length == 0 ? part.protoModuleCrew[0] : part.protoModuleCrew.Find(k => k.name == args[0]), part, part.airlock, true);
            if (eva == null) throw new InvalidOperationException("KSP refused the EVA");
            return eva.vessel.id.ToString();
        }

        /// <summary>
        /// Puts the active kerbal upright on the ground, the given meters to the north and east of itself or of another vessel. A drop from
        /// the hatch often ends in a long ragdoll.
        /// </summary>
        private static object Stand(string[] args)
        {
            const int scenery = 1 << 15;
            var vessel = FlightGlobals.ActiveVessel;
            var eva = vessel.FindPartModuleImplementing<KerbalEVA>();
            if (eva.OnALadder) eva.fsm.RunEvent(eva.On_ladderLetGo);
            if (eva.isRagdoll) eva.fsm.RunEvent(eva.On_recover_start);
            eva.stumbleThreshold = float.MaxValue;

            var up = (Vector3)vessel.upAxis;
            float Meters(int index) => args.Length > index ? float.Parse(args[index], System.Globalization.CultureInfo.InvariantCulture) : 0;
            var origin = args.Length > 2 ? VesselCommands.Find(args[2]) : vessel;
            var beside = origin.transform.position + (Vector3)vessel.north * Meters(0) + (Vector3)vessel.east * Meters(1);
            if (!Physics.Raycast(beside + up * 50, -up, out var ground, 5000, scenery)) throw new InvalidOperationException("No ground there");
            vessel.SetRotation(Quaternion.LookRotation(vessel.north, up));

            // Seen from high above, the ground is still rough. Where it is too low KSP takes the kerbal for one that crashed through it.
            var body = vessel.mainBody;
            body.GetLatLonAlt(ground.point, out var latitude, out var longitude, out var altitude);
            var missing = body.pqsController == null ? 0 : Math.Max(0, body.TerrainAltitude(latitude, longitude, true) - altitude);
            Move(eva, ground.point + up * (0.4f + (float)missing));
            return eva.fsm.currentStateName;
        }

        /// <summary>
        /// How high a vessel is for KSP, how high it is drawn, and what is how far below it.
        /// </summary>
        private static object Ground(string[] args)
        {
            var vessel = VesselCommands.Find(args[0]);
            var position = vessel.transform.position;
            var found = Physics.Raycast(position + (Vector3)vessel.upAxis, -(Vector3)vessel.upAxis, out var ground, 50, 1 << 15);
            return new Dictionary<string, object>
            {
                ["altitude"] = vessel.altitude,
                ["drawn"] = FlightGlobals.getAltitudeAtPos((Vector3d)position, vessel.mainBody),
                ["above"] = found ? ground.distance - 1 : (float?)null,
                ["ground"] = found ? ground.collider.name : null,
                ["landedAt"] = vessel.landedAt,
                ["packed"] = vessel.packed,
                ["kinematic"] = vessel.rootPart?.rb?.isKinematic,
            };
        }

        internal static void Move(KerbalEVA eva, Vector3d position)
        {
            // KSP ties a kerbal that stands still to the ground, and it would jump back there.
            AccessTools.Method(typeof(KerbalEVA), "RemoveRBAnchor").Invoke(eva, null);
            // KSP puts a part back when the ground is between two positions, and over a kilometer it always is.
            if (eva.part.collisionEnhancer) eva.part.collisionEnhancer.framesToSkip = 10;
            eva.vessel.SetPosition(position);
            eva.vessel.SetWorldVelocity(Vector3d.zero);
        }

        /// <summary>
        /// Lets a kerbal use its parachute, which KSP only allows with some experience.
        /// </summary>
        private static object Skydiver(string[] args)
        {
            FlightGlobals.Vessels.First(v => v.id == new Guid(args[0])).GetComponent<ModuleEvaChute>().SetEVAChuteActive(true);
            return null;
        }

        /// <summary>
        /// Lifts the active kerbal by the given meters and lets it open the parachute.
        /// </summary>
        private static object Parachute(string[] args)
        {
            var eva = FlightGlobals.ActiveVessel.evaController;
            Move(eva, eva.transform.position + (Vector3)eva.vessel.upAxis * float.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture));
            eva.GetComponent<ModuleEvaChute>().Repack();
            eva.GetComponent<ModuleEvaChute>().Deploy();
            return null;
        }

        /// <summary>
        /// Makes Kerbin pull like a smaller body, in Kerbin's own gravity. KSP picks the way a kerbal walks by it.
        /// </summary>
        private static object Gravity(string[] args)
        {
            var gees = float.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture);
            FlightGlobals.GetHomeBody().GeeASL = gees;
            PhysicsGlobals.GraviticForceMultiplier = gees;
            return null;
        }

        /// <summary>
        /// Puts the active kerbal into the sea east of the space center. Answers how many meters it moved.
        /// </summary>
        private static object Sea()
        {
            var vessel = FlightGlobals.ActiveVessel;
            var body = vessel.mainBody;
            var degreesPerMeter = 180 / (Math.PI * body.Radius);
            var longitude = vessel.longitude;
            while (body.TerrainAltitude(vessel.latitude, longitude, true) > -5) longitude += 20 * degreesPerMeter;

            var meters = (longitude - vessel.longitude) / degreesPerMeter;
            Move(vessel.evaController, body.GetWorldSurfacePosition(vessel.latitude, longitude, 0));
            return Math.Round(meters);
        }

        private static object Ignite(string[] args)
        {
            FlightInputHandler.state.mainThrottle = 1;
            foreach (var engine in FlightGlobals.ActiveVessel.FindPartModulesImplementing<ModuleEngines>())
            {
                engine.part.force_activate();
                engine.Activate();
            }

            return null;
        }

        /// <summary>
        /// Renders the cameras to a file. A normal screenshot is black while the monitor is off. The UI is not in it.
        /// </summary>
        private static object Shot(string[] args)
        {
            foreach (var news in FindObjectsOfType<MonoBehaviour>().Where(m => m is WhatsNewDialog || m is SerenityAboutDialog || m is MakingHistoryAboutDialog))
                DestroyImmediate(news.gameObject);

            var target = new RenderTexture(ShotWidth, ShotWidth * 9 / 16, 24);
            foreach (var camera in Camera.allCameras.Where(c => c.targetTexture == null).OrderBy(c => c.depth))
            {
                camera.targetTexture = target;
                camera.Render();
                camera.targetTexture = null;
            }

            var active = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            RenderTexture.active = active;
            File.WriteAllBytes(Path.Combine(Dir, args[0] + ".jpg"), image.EncodeToJPG(80));
            Destroy(image);
            target.Release();
            return null;
        }

        /// <summary>
        /// A picture of the whole screen with KSP's and LMP's windows and labels. It does not work while the monitor is off.
        /// </summary>
        private static object Screenshot(string[] args)
        {
            MainSystem.Singleton.StartCoroutine(TakeScreenshot(Path.Combine(Dir, args[0] + ".jpg")));
            return null;
        }

        private static System.Collections.IEnumerator TakeScreenshot(string file)
        {
            var onlyWindows = OnlyWindows.AreDrawn;
            OnlyWindows.Draw(false);
            var interval = UnityEngine.Rendering.OnDemandRendering.renderFrameInterval;
            UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = 1;
            yield return null;
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            var image = ScreenCapture.CaptureScreenshotAsTexture();
            UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = interval;
            OnlyWindows.Draw(onlyWindows);
            File.WriteAllBytes(file, image.EncodeToJPG(50));
            Destroy(image);
        }

        /// <summary>
        /// Opens or closes one of LMP's windows, named without "LmpClient.Windows".
        /// </summary>
        public static object OpenWindow(string[] args)
        {
            var window = AccessTools.TypeByName("LmpClient.Windows." + args[0]);
            AccessTools.Property(window, "Display").SetValue(AccessTools.Property(window, "Singleton").GetValue(null, null), bool.Parse(args[1]), null);
            return null;
        }

        /// <summary>
        /// What KSP does when the ladder of a kerbal goes on only in one direction. With the short ladders of ReStock that is so right at the hatch.
        /// </summary>
        private static object LadderEnd()
        {
            var eva = FlightGlobals.ActiveVessel.evaController;
            eva.fsm.RunEvent(eva.On_ladderEndReached);
            return new Dictionary<string, object> { ["state"] = eva.fsm.currentStateName, ["hatch"] = (Part)AccessTools.Field(typeof(KerbalEVA), "currentAirlockPart").GetValue(eva) != null };
        }

        /// <summary>
        /// Whether LMP lets a kerbal board at the end of a ladder, for the next one that goes outside.
        /// </summary>
        private static void BoardAtEnd(bool isPossible)
        {
            var setup = AccessTools.Method(typeof(KerbalEVA), "SetupFSM");
            var patch = AccessTools.Method(AccessTools.TypeByName("LmpClient.Harmony.KerbalEVA_SetupFSM"), "PostfixSetupFSM");
            LmpClient.Base.HarmonyPatcher.HarmonyInstance.Unpatch(setup, patch);
            if (isPossible) LmpClient.Base.HarmonyPatcher.HarmonyInstance.Patch(setup, postfix: new HarmonyMethod(patch));
        }

        /// <summary>
        /// Points the camera at a vessel from the given distance, optionally from above (0 to 1.5).
        /// </summary>
        private static object Look(string[] args)
        {
            FlightCamera.SetTarget(FlightGlobals.Vessels.First(v => v.id == new Guid(args[0])));
            FlightCamera.fetch.SetDistanceImmediate(float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture));
            if (args.Length > 2) FlightCamera.fetch.camPitch = float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture);
            return null;
        }

        internal static void HoldKey(KeyBinding key, float seconds) => Held[key] = (Time.frameCount + 1, Time.unscaledTime + seconds);

        private static object Hold(string[] args)
        {
            var field = typeof(GameSettings).GetField(args[0], BindingFlags.Public | BindingFlags.Static)
                        ?? throw new ArgumentException("No key binding named " + args[0]);
            HoldKey((KeyBinding)field.GetValue(null), float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture));
            _lastHold = new Dictionary<string, object> { ["pitch"] = 0f, ["angle"] = 0f, ["locks"] = "" };
            return null;
        }

        private static Dictionary<string, object> _lastHold;

        /// <summary>
        /// What the last held key did: how far it moved the controls, how far the vessel turned since then, also more than once around, and
        /// what blocked the controls. With this a key that the harness did not hold can be told from one that the game ignored.
        /// </summary>
        [HarmonyPatch(typeof(FlightInputHandler), "FixedUpdate")]
        private static class LastHold
        {
            private static void Postfix()
            {
                var vessel = FlightGlobals.ActiveVessel;
                if (_lastHold == null || vessel == null || vessel.packed) return;
                _lastHold["pitch"] = Mathf.Max((float)_lastHold["pitch"], Mathf.Abs(vessel.ctrlState.pitch));
                _lastHold["angle"] = (float)_lastHold["angle"] + vessel.angularVelocity.magnitude * Mathf.Rad2Deg * Time.fixedDeltaTime;
                if (!InputLockManager.IsUnlocked(ControlTypes.PITCH)) _lastHold["locks"] = string.Join(", ", InputLockManager.lockStack.Keys);
            }
        }

        /// <summary>
        /// Without a graphics device, rendering a crew portrait crashes the game (seen on Linux with Wine). On a CPU it is slow.
        /// </summary>
        [HarmonyPatch]
        private static class NoPortraitsWithoutGraphics
        {
            private static IEnumerable<MethodBase> TargetMethods() => new[] { typeof(Kerbal), typeof(KerbalEVA) }
                .Select(type => AccessTools.Method(type, "kerbalAvatarUpdateCycle"));

            private static bool Prefix(ref System.Collections.IEnumerator __result)
            {
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null && !OnlyScreenshots) return true;
                __result = new object[0].GetEnumerator();
                return false;
            }
        }

        /// <summary>
        /// The same for the pictures that KSP draws of a saved craft and of the part in the hand
        /// </summary>
        [HarmonyPatch(typeof(ShipConstruction), "RenderCamera")]
        private static class NoPicturesWithoutGraphics
        {
            private static bool Prefix(int width, int height, ref Texture2D __result)
            {
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) return true;
                __result = new Texture2D(width, height, TextureFormat.ARGB32, false);
                return false;
            }
        }

        [HarmonyPatch(typeof(KeyBinding), nameof(KeyBinding.GetKey))]
        private static class HeldKeys
        {
            private static void Postfix(KeyBinding __instance, ref bool __result) =>
                __result |= Held.TryGetValue(__instance, out var hold) && Time.unscaledTime < hold.Until;
        }

        [HarmonyPatch(typeof(KeyBinding), nameof(KeyBinding.GetKeyDown))]
        private static class PressedKeys
        {
            private static void Postfix(KeyBinding __instance, ref bool __result) =>
                __result |= Held.TryGetValue(__instance, out var hold) && Time.frameCount == hold.FirstFrame;
        }

        [HarmonyPatch(typeof(KeyBinding), nameof(KeyBinding.GetKeyUp))]
        private static class ReleasedKeys
        {
            private static readonly Dictionary<KeyBinding, (int Pressed, int Released)> Released = new Dictionary<KeyBinding, (int, int)>();

            private static void Postfix(KeyBinding __instance, ref bool __result)
            {
                if (!Held.TryGetValue(__instance, out var hold) || Time.unscaledTime < hold.Until) return;
                if (!Released.TryGetValue(__instance, out var last) || last.Pressed != hold.FirstFrame) Released[__instance] = last = (hold.FirstFrame, Time.frameCount);
                __result |= last.Released == Time.frameCount;
            }
        }
    }
}
