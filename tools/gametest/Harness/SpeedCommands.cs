using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using HarmonyLib;
using Lidgren.Network;
using LmpClient;
using LmpClient.Base;
using LmpClient.Network;
using LmpClient.Systems;
using LmpClient.Windows;
using UnityEngine.LowLevel;

namespace LmpTestHarness
{
    /// <summary>
    /// What a frame costs: the time in each part of Unity's frame without the wait for the next one, the garbage, and the bytes over the network.
    /// With "detail" also the time in every routine, window, message handler and Harmony patch of LMP. The clocks cost time themselves, so the
    /// whole frame is measured without them.
    /// </summary>
    internal static class SpeedCommands
    {
        private const string Wait = "Initialization"; // here Unity waits for the next frame
        private const string TimerId = "LmpTestHarness.Speed";

        private sealed class Cost
        {
            public string Name;
            public long Calls, Ticks, Longest, Bytes;
        }

        private struct Running
        {
            public int Index;
            public long Since, Memory;
        }

        private static readonly List<Cost> Costs = new List<Cost>();
        private static readonly Dictionary<MethodBase, int> Indexes = new Dictionary<MethodBase, int>();
        private static readonly Running[] Stack = new Running[256];
        private static int _depth, _mainThread;

        private static string[] _phases;
        private static long[] _spent;
        private static long _phaseSince, _memory, _garbage;
        private static int _collections, _steps;
        private static bool _measures, _countsPackets;
        private static readonly List<double> Frames = new List<double>();
        private static readonly List<double[]> PhaseTimes = new List<double[]>();
        private static readonly List<double[]> Bursts = new List<double[]>();
        private static readonly Stopwatch Whole = new Stopwatch();
        private static long _sent, _received;

        public static object Run(string[] args)
        {
            switch (args[0])
            {
                case "start":
                    AddMarkers();
                    Costs.ForEach(cost => cost.Calls = cost.Ticks = cost.Longest = cost.Bytes = 0);
                    Frames.Clear();
                    PhaseTimes.Clear();
                    Bursts.Clear();
                    _garbage = _steps = 0;
                    _depth = 0;
                    _memory = -1;
                    _collections = GC.CollectionCount(0);
                    CountPackets();
                    _sent = _received = 0;
                    Whole.Reset();
                    Whole.Start();
                    _measures = true;
                    return Process.GetCurrentProcess().Id;
                case "stop":
                    _measures = false;
                    return Result();
                case "draw": // so many frames, on a machine that otherwise only draws pictures
                    MainSystem.Singleton.StartCoroutine(Draw(int.Parse(args[1])));
                    return null;
                case "draws":
                    return UnityEngine.Rendering.OnDemandRendering.renderFrameInterval == 1;
                case "detail":
                    if (args[1] == "ksp") AddTimers(FrameMethodsOfKsp());
                    else if (bool.Parse(args[1])) AddTimers(MethodsOfLmp());
                    else new HarmonyLib.Harmony(TimerId).UnpatchAll(TimerId);
                    return Costs.Count;
                default:
                    throw new ArgumentException(args[0]);
            }
        }

        /// <summary>
        /// How much the speed that LMP gave the parts of a vessel differs at most from the one that KSP calculates for each.
        /// </summary>
        public static object SpeedOfParts(string[] args)
        {
            var vessel = FlightGlobals.Vessels.First(v => v.id == new Guid(args[0]));
            return vessel.parts.Select(part =>
            {
                var given = part.vel;
                part.ResumeVelocity();
                return new[] { (part.vel - given).magnitude, given.magnitude };
            }).OrderByDescending(difference => difference[0]).First();
        }

        /// <summary>A sandbox of KSP itself, without a server, to compare with.</summary>
        public static object StartLocalGame()
        {
            const string folder = "speedtest";
            HighLogic.SaveFolder = folder;
            HighLogic.CurrentGame = GamePersistence.CreateNewGame(folder, Game.Modes.SANDBOX,
                GameParameters.GetDefaultParameters(Game.Modes.SANDBOX, GameParameters.Preset.Normal), "Squad/Flags/default", GameScenes.SPACECENTER, EditorFacility.VAB);
            GamePersistence.SaveGame("persistent", folder, SaveMode.OVERWRITE);
            HighLogic.CurrentGame.Start();
            return null;
        }

        private static IEnumerator Draw(int frames)
        {
            var interval = UnityEngine.Rendering.OnDemandRendering.renderFrameInterval;
            UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = 1;
            for (var i = 0; i < frames; i++) yield return new UnityEngine.WaitForEndOfFrame();
            UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = interval;
        }

        /// <summary>Lidgren is built without its own statistics.</summary>
        private static void CountPackets()
        {
            if (_countsPackets) return;
            _countsPackets = true;
            var harmony = new HarmonyLib.Harmony("LmpTestHarness.Packets");
            harmony.Patch(AccessTools.Method(typeof(NetPeer), "SendPacket"), new HarmonyMethod(typeof(SpeedCommands), nameof(Sent)));
            harmony.Patch(AccessTools.Method(typeof(Socket), nameof(Socket.ReceiveFrom), new[] { typeof(byte[]), typeof(int), typeof(int), typeof(SocketFlags),
                typeof(EndPoint).MakeByRefType() }), postfix: new HarmonyMethod(typeof(SpeedCommands), nameof(Received)));
        }

        private static void Sent(int numBytes) => Interlocked.Add(ref _sent, numBytes);

        private static void Received(int __result) => Interlocked.Add(ref _received, __result);

        private static object Result()
        {
            var seconds = Whole.Elapsed.TotalSeconds;
            var sorted = Frames.OrderBy(f => f).ToList();
            double At(double part) => sorted.Count == 0 ? 0 : sorted[(int)((sorted.Count - 1) * part)];
            return new Dictionary<string, object>
            {
                ["seconds"] = seconds,
                ["frames"] = Frames.Count,
                ["steps"] = _steps,
                ["mean"] = Frames.DefaultIfEmpty(0).Average(),
                ["median"] = At(0.5),
                ["slowest"] = At(0.99),
                ["longest"] = At(1),
                ["phases"] = _phases.Select((name, i) => new { name, ms = PhaseTimes.Select(p => p[i]).DefaultIfEmpty(0).Average() }).ToDictionary(p => p.name, p => p.ms),
                ["garbage"] = Frames.Count == 0 ? 0 : _garbage / (double)Frames.Count,
                ["bursts"] = Bursts,
                ["collections"] = GC.CollectionCount(0) - _collections,
                ["sent"] = _sent / seconds,
                ["received"] = _received / seconds,
                ["costs"] = Costs.Where(c => c.Calls > 0).OrderByDescending(c => c.Ticks).ToDictionary(c => c.Name, c => new[]
                {
                    c.Calls / (double)Math.Max(1, Frames.Count), c.Ticks * 1e6 / Stopwatch.Frequency / Math.Max(1, Frames.Count),
                    c.Longest * 1e6 / Stopwatch.Frequency, c.Bytes / (double)Math.Max(1, Frames.Count)
                }),
            };
        }

        private static void AddMarkers()
        {
            if (_phases != null) return;
            _mainThread = Thread.CurrentThread.ManagedThreadId;
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            _phases = loop.subSystemList.Select(s => s.type.Name).ToArray();
            _spent = new long[_phases.Length];
            for (var i = 0; i < loop.subSystemList.Length; i++)
            {
                var index = i;
                loop.subSystemList[i].subSystemList = new[] { new PlayerLoopSystem { type = typeof(Running), updateDelegate = () => Enter(index) } }
                    .Concat(loop.subSystemList[i].subSystemList ?? new PlayerLoopSystem[0])
                    .Concat(new[] { new PlayerLoopSystem { type = typeof(Cost), updateDelegate = () => Leave(index) } }).ToArray();
            }
            PlayerLoop.SetPlayerLoop(loop);
        }

        private static void Enter(int phase)
        {
            if (phase == 0) NextFrame();
            _phaseSince = Stopwatch.GetTimestamp();
        }

        private static void Leave(int phase)
        {
            _spent[phase] += Stopwatch.GetTimestamp() - _phaseSince;
            if (_phases[phase] == "FixedUpdate") _steps++;
        }

        private static void NextFrame()
        {
            if (_measures)
            {
                var memory = GC.GetTotalMemory(false);
                if (_memory >= 0)
                {
                    var times = _spent.Select(ticks => ticks * 1e3 / Stopwatch.Frequency).ToArray();
                    PhaseTimes.Add(times);
                    Frames.Add(times.Where((_, i) => _phases[i] != Wait).Sum());
                    if (memory > _memory) _garbage += memory - _memory;
                    if (memory - _memory > 500_000) Bursts.Add(new[] { Whole.Elapsed.TotalSeconds, (memory - _memory) / 1024d });
                }
                _memory = GC.GetTotalMemory(false);
            }
            Array.Clear(_spent, 0, _spent.Length);
            _depth = 0;
        }

        /// <summary>Everything that KSP and the mods do in a frame, to find out what makes the garbage.</summary>
        private static IEnumerable<MethodBase> FrameMethodsOfKsp()
        {
            var names = new HashSet<string> { "Update", "FixedUpdate", "LateUpdate", "OnGUI", "OnUpdate", "OnFixedUpdate", "OnLateUpdate", "UpdateNetwork", "UpdateOccluders", "UpdateShortestPaths",
                "OnNetworkPreUpdate", "OnNetworkPostUpdate", "UpdateComm", "UpdateCaches", "UpdateOrbit", "ProcessLabel", "OnUpdateIcon", "OnUpdateCaption", "Rebuild" };
            return AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name != "LmpTestHarness" && a.GetName().Name != "mscorlib" && !a.IsDynamic).SelectMany(a =>
                {
                    try { return a.GetTypes(); }
                    catch (ReflectionTypeLoadException) { return Type.EmptyTypes; }
                })
                .Where(t => t.IsClass && !t.ContainsGenericParameters && (typeof(UnityEngine.MonoBehaviour).IsAssignableFrom(t) || t.Namespace == "CommNet"))
                .SelectMany(t => t.GetMethods(All | BindingFlags.DeclaredOnly)).Where(m => names.Contains(m.Name));
        }

        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        private static List<MethodBase> MethodsOfLmp()
        {
            const BindingFlags all = All;
            var lmp = typeof(MainSystem).Assembly;
            var methods = new List<MethodBase>();

            foreach (var system in (IEnumerable)AccessTools.Field(typeof(SystemsHandler), "_systems").GetValue(null))
                foreach (var list in new[] { "FixedUpdateRoutines", "UpdateRoutines", "LateUpdateRoutines" })
                    methods.AddRange(((List<RoutineDefinition>)Traverse.Create(system).Property(list).GetValue()).Select(r =>
                        ((Action)AccessTools.PropertyGetter(typeof(RoutineDefinition), "Method").Invoke(r, null)).Method));
            foreach (var window in (IEnumerable)AccessTools.Field(typeof(WindowsHandler), "Windows").GetValue(null))
                methods.AddRange(new[] { "Update", "DrawGui", "DrawWindowContent" }.Select(name => AccessTools.DeclaredMethod(window.GetType(), name)));
            foreach (var type in new[] { typeof(SystemsHandler), typeof(WindowsHandler), typeof(MainSystem) })
                methods.AddRange(new[] { "Update", "FixedUpdate", "LateUpdate", "OnGui", "OnGUI" }.Select(name => type.GetMethod(name, all | BindingFlags.DeclaredOnly)));
            methods.AddRange(new[] { "PlayerNameTags", "VoiceSign", "MarkerLabels" }.Select(name => lmp.GetTypes().FirstOrDefault(t => t.Name == name)?.GetMethods(all).FirstOrDefault(m => m.Name == "Draw" && m.GetParameters().Length == 0)));
            foreach (var name in new[] { "VesselFlightStateSys.VesselFlightStateSystem:SendFlightState", "VesselPositionSys.VesselPositionSystem:HandleVesselUpdates",
                         "VesselPositionSys.VesselPositionSystem:SendVesselPositionUpdates", "TimeSync.TimeSyncSystem:UpdateUniversalTime", "TimeSync.TimeSyncSystem:CheckGameTime" })
                methods.Add(lmp.GetType("LmpClient.Systems." + name.Split(':')[0])?.GetMethod(name.Split(':')[1], all));
            methods.AddRange(lmp.GetTypes().Where(t => t.IsClass && !t.IsAbstract && typeof(LmpClient.Base.Interface.IMessageHandler).IsAssignableFrom(t))
                .Select(t => t.GetMethod("HandleMessage", all | BindingFlags.DeclaredOnly)));
            methods.AddRange(lmp.GetTypes().Where(t => t.IsClass && t.Name.EndsWith("Events") && t.Namespace?.StartsWith("LmpClient.Systems") == true)
                .SelectMany(t => t.GetMethods(all | BindingFlags.DeclaredOnly)).Where(m => m.ReturnType == typeof(void)));
            methods.AddRange(HarmonyLib.Harmony.GetAllPatchedMethods().Select(HarmonyLib.Harmony.GetPatchInfo).Where(info => info != null)
                .SelectMany(info => info.Prefixes.Concat(info.Postfixes).Concat(info.Finalizers)).Where(patch => patch.PatchMethod.DeclaringType?.Assembly == lmp)
                .Select(patch => (MethodBase)patch.PatchMethod));
            return methods;
        }

        private static void AddTimers(IEnumerable<MethodBase> methods)
        {
            var harmony = new HarmonyLib.Harmony(TimerId);
            var timer = new HarmonyMethod(typeof(SpeedCommands), nameof(Timed));
            foreach (var method in methods.Where(m => m != null && !m.IsAbstract && m.GetMethodBody() != null && !m.ContainsGenericParameters && m.DeclaringType?.IsGenericType != true).Distinct())
            {
                if (!Indexes.ContainsKey(method))
                {
                    var name = $"{method.DeclaringType?.FullName?.Replace("LmpClient.", "")}.{method.Name}";
                    if (Costs.Any(c => c.Name == name)) name += $" ({Costs.Count})";
                    Indexes[method] = Costs.Count;
                    Costs.Add(new Cost { Name = name });
                }
                try
                {
                    harmony.Patch(method, transpiler: timer);
                }
                catch (Exception e)
                {
                    UnityEngine.Debug.Log($"[Harness]: no clock for {Costs[Indexes[method]].Name}: {e.Message}");
                }
            }
        }

        private static IEnumerable<CodeInstruction> Timed(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var index = Indexes[__originalMethod];
            yield return new CodeInstruction(OpCodes.Ldc_I4, index);
            yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(SpeedCommands), nameof(Begin)));
            foreach (var instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Ret)
                {
                    var end = new CodeInstruction(OpCodes.Ldc_I4, index);
                    end.labels.AddRange(instruction.labels);
                    instruction.labels.Clear();
                    yield return end;
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(SpeedCommands), nameof(End)));
                }
                yield return instruction;
            }
        }

        public static void Begin(int index)
        {
            if (!_measures || _depth >= Stack.Length || Thread.CurrentThread.ManagedThreadId != _mainThread) return;
            Stack[_depth].Index = index;
            Stack[_depth].Memory = GC.GetTotalMemory(false);
            Stack[_depth++].Since = Stopwatch.GetTimestamp();
        }

        public static void End(int index)
        {
            if (!_measures || Thread.CurrentThread.ManagedThreadId != _mainThread) return;
            var now = Stopwatch.GetTimestamp();
            while (_depth > 0)
            {
                var running = Stack[--_depth];
                if (running.Index != index) continue; // it ended with an exception
                var cost = Costs[index];
                cost.Calls++;
                cost.Ticks += now - running.Since;
                cost.Longest = Math.Max(cost.Longest, now - running.Since);
                cost.Bytes += Math.Max(0, GC.GetTotalMemory(false) - running.Memory);
                return;
            }
        }
    }
}
