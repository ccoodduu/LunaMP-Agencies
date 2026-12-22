using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using LmpClient;
using LmpClient.Network;
using LmpClient.Systems.Lock;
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
        private static readonly Dictionary<KeyBinding, (float From, float Until)> Held = new Dictionary<KeyBinding, (float, float)>();
        private readonly Dictionary<string, Func<string[], object>> _verbs = new Dictionary<string, Func<string[], object>>();
        private float _nextPoll;

        public void Awake()
        {
            DontDestroyOnLoad(this);
            Application.runInBackground = true;
            Directory.CreateDirectory(Dir);

            _verbs["status"] = _ => Status();
            _verbs["dump"] = _ => Dump();
            _verbs["connect"] = a => { NetworkConnection.ConnectToServer(a[0], int.Parse(a[1]), ""); return null; };
            _verbs["disconnect"] = _ => { MainSystem.Singleton.DisconnectFromGame(); return null; };
            _verbs["scene"] = a => { HighLogic.LoadScene((GameScenes)Enum.Parse(typeof(GameScenes), a[0])); return null; };
            _verbs["launch"] = Launch;
            _verbs["eva"] = _ => Eva();
            _verbs["hold"] = Hold;
            _verbs["switch"] = a => { FlightGlobals.SetActiveVessel(FlightGlobals.Vessels.First(v => v.id == new Guid(a[0]))); return null; };
            _verbs["iva"] = _ => CameraManager.Instance.SetCameraIVA();
            _verbs["freeiva"] = FreeIvaCommands.Run;
            _verbs["shot"] = Shot;
            _verbs["quit"] = _ => { Application.Quit(); return null; };

            new HarmonyLib.Harmony("LmpTestHarness").PatchAll(typeof(Harness).Assembly);
        }

        public void Update()
        {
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

        private static Dictionary<string, object> Status() => new Dictionary<string, object>
        {
            ["scene"] = HighLogic.LoadedScene.ToString(),
            ["lmp"] = MainSystem.NetworkState.ToString(),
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
                ["loaded"] = vessel.loaded,
                ["packed"] = vessel.packed,
                ["situation"] = vessel.situation.ToString(),
                ["lat"] = vessel.latitude,
                ["lon"] = vessel.longitude,
                ["alt"] = vessel.altitude,
                ["srfSpeed"] = vessel.srfSpeed,
                ["crew"] = vessel.GetVesselCrew().Select(c => c.name).ToList(),
                ["control"] = LockSystem.LockQuery.GetControlLockOwner(vessel.id),
            };

            var eva = vessel.loaded ? vessel.FindPartModuleImplementing<KerbalEVA>() : null;
            if (eva != null)
            {
                var animation = eva.GetComponent<Animation>();
                info["eva"] = new Dictionary<string, object>
                {
                    ["state"] = eva.fsm?.currentStateName,
                    ["playing"] = animation == null
                        ? null
                        : animation.Cast<AnimationState>().Where(s => s.enabled && s.weight > 0.01f)
                            .ToDictionary(s => s.name, s => Math.Round(s.weight, 2)),
                    ["jetpack"] = eva.JetpackDeployed,
                    ["lamp"] = eva.lampOn,
                };
            }

            return info;
        }

        private static object Launch(string[] args)
        {
            var craft = Path.Combine(KSPUtil.ApplicationRootPath, "Ships", args[0]);
            var site = args.Length > 1 ? args[1] : "LaunchPad";
            foreach (var old in ShipConstruction.FindVesselsLandedAt(HighLogic.CurrentGame.flightState, site))
                ShipConstruction.RecoverVesselFromFlight(old, HighLogic.CurrentGame.flightState, true);
            var manifest = HighLogic.CurrentGame.CrewRoster.DefaultCrewForVessel(ConfigNode.Load(craft), null, true, false);
            FlightDriver.StartWithNewLaunch(craft, HighLogic.CurrentGame.flagURL, site, manifest);
            return manifest.GetAllCrew(false).Select(c => c.name).ToList();
        }

        private static object Eva()
        {
            var part = FlightGlobals.ActiveVessel.parts.First(p => p.protoModuleCrew.Count > 0 && p.airlock != null);
            var eva = FlightEVA.fetch.spawnEVA(part.protoModuleCrew[0], part, part.airlock, true);
            if (eva == null) throw new InvalidOperationException("KSP refused the EVA");
            // Otherwise the drop from the hatch makes the kerbal tumble, and how long it stays down varies.
            eva.stumbleThreshold = float.MaxValue;
            return eva.vessel.id.ToString();
        }

        /// <summary>
        /// Renders the cameras to a file. A normal screenshot is black while the monitor is off. The UI is not in it.
        /// </summary>
        private static object Shot(string[] args)
        {
            var target = new RenderTexture(1280, 720, 24);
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
            File.WriteAllBytes(Path.Combine(Dir, args[0] + ".png"), image.EncodeToPNG());
            Destroy(image);
            target.Release();
            return null;
        }

        private static object Hold(string[] args)
        {
            var field = typeof(GameSettings).GetField(args[0], BindingFlags.Public | BindingFlags.Static)
                        ?? throw new ArgumentException("No key binding named " + args[0]);
            Held[(KeyBinding)field.GetValue(null)] =
                (Time.unscaledTime, Time.unscaledTime + float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture));
            return null;
        }

        /// <summary>
        /// Without a graphics device, rendering a crew portrait crashes the game (seen on Linux with Wine).
        /// </summary>
        [HarmonyPatch]
        private static class NoPortraitsWithoutGraphics
        {
            private static IEnumerable<MethodBase> TargetMethods() => new[] { typeof(Kerbal), typeof(KerbalEVA) }
                .Select(type => AccessTools.Method(type, "kerbalAvatarUpdateCycle"));

            private static bool Prefix(ref System.Collections.IEnumerator __result)
            {
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) return true;
                __result = new object[0].GetEnumerator();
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
                __result |= Held.TryGetValue(__instance, out var hold) && Time.unscaledTime < hold.From + 0.1f;
        }
    }
}
