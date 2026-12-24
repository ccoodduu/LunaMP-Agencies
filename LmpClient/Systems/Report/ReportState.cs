using LmpClient.Network;
using LmpClient.Systems.Aboard;
using LmpClient.Systems.Agency;
using LmpClient.Systems.Lock;
using LmpClient.Systems.Status;
using LmpClient.Systems.Warp;
using LmpCommon.Agency;
using LmpCommon.Report;
using LmpCommon.Time;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static System.FormattableString;

namespace LmpClient.Systems.Report
{
    /// <summary>
    /// What the game is doing at the moment, one line for each thing. Only from the Unity thread.
    /// </summary>
    public static class ReportState
    {
        public static string[] Describe()
        {
            var lines = new List<string>();
            foreach (var part in new Func<IEnumerable<string>>[] { Computer, Game, Vessel, Clock, Players, Locks })
            {
                try
                {
                    lines.AddRange(part());
                }
                catch (Exception e)
                {
                    // The state is described because something is broken.
                    lines.Add($"{part.Method.Name}: could not be read, {e.GetType().Name}: {e.Message}");
                }
            }

            return lines.ToArray();
        }

        private static IEnumerable<string> Computer()
        {
            yield return $"state of: {ReportFile.Time(DateTimeOffset.Now)}";
            yield return $"ksp: {Versioning.GetVersionStringFull()}";
            yield return $"system: {SystemInfo.operatingSystem}, {SystemInfo.processorType} ({SystemInfo.processorCount}), {SystemInfo.systemMemorySize} MB, " +
                         $"{SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsMemorySize} MB), {Screen.width}x{Screen.height}";
            yield return $"memory: {GC.GetTotalMemory(false) >> 20} MB of objects, {UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() >> 20} MB in Unity";
            yield return $"running for: {TimeSpan.FromSeconds((int)Time.realtimeSinceStartup)}, frame {Time.frameCount}";
        }

        private static IEnumerable<string> Game()
        {
            yield return Invariant($"scene: {HighLogic.LoadedScene}, for {Time.timeSinceLevelLoad:0} s, last frame {Time.unscaledDeltaTime * 1000:0} ms");
            yield return Invariant($"connection: {MainSystem.NetworkState}, ping {NetworkStatistics.PingSec * 1000:0} ms, {NetworkSender.OutgoingMessages.Count} messages waiting");
            yield return $"vessels: {FlightGlobals.Vessels?.Count ?? 0}, {FlightGlobals.VesselsLoaded?.Count ?? 0} loaded";
            yield return $"input locks: {string.Join(", ", InputLockManager.lockStack.Keys.ToArray())}";
        }

        private static IEnumerable<string> Vessel()
        {
            var vessel = HighLogic.LoadedSceneIsFlight ? FlightGlobals.ActiveVessel : null;
            if (vessel == null) yield break;
            yield return Invariant($"vessel: {vessel.GetDisplayName()} ({vessel.id}), {vessel.vesselType}, {vessel.situation} at {vessel.mainBody.bodyName}, altitude {vessel.altitude:0} m, speed {vessel.srfSpeed:0.0} m/s") +
                         $", {vessel.parts.Count} parts, {(vessel.packed ? "packed" : "unpacked")}, crew {string.Join(", ", vessel.GetVesselCrew().Select(k => k.name).ToArray())}";
            yield return $"pilot: {AboardSystem.Singleton.Pilot}, own kerbal {AboardSystem.Singleton.OwnKerbal}, camera {(CameraManager.Instance == null ? "none" : CameraManager.Instance.currentCameraMode.ToString())}";
        }

        private static IEnumerable<string> Clock()
        {
            yield return Invariant($"clock: {Planetarium.GetUniversalTime():0.00} s, {TimeWarp.CurrentRate}x, corrected by {-LunaNetworkTime.TimeDifference.TotalMilliseconds:0} ms");
            if (MainSystem.NetworkState < LmpCommon.Enums.ClientState.Running) yield break;
            var warp = WarpSystem.Singleton;
            yield return Invariant($"subspace: {warp.CurrentSubspace}, {warp.CurrentSubspaceTimeDifference:0.00} s from the server");
            if (SharedWarp.Enabled && warp.SharedWarp.State != null) yield return $"warp: {warp.SharedWarp.State.State}, proposed by {warp.SharedWarp.State.Proposer}, slowest {warp.SharedWarp.State.Slowest}";
        }

        private static IEnumerable<string> Players()
        {
            yield return "players:";
            foreach (var player in StatusSystem.Singleton.PlayerStatusList.Values) yield return $"  {player.PlayerName}: {player.DisplayText}";
            var mine = AgencySystem.Singleton.MyAgencyId;
            yield return "agencies:";
            foreach (AgencyInfo agency in AgencySystem.Singleton.KnownAgencies.Values)
                yield return Invariant($"  {agency.Name} ({agency.Id}){(agency.Id == mine ? ", mine" : "")}: funds {agency.Funds:0}, science {agency.Science:0.0}, reputation {agency.Reputation:0.0}");
        }

        private static IEnumerable<string> Locks()
        {
            yield return "locks:";
            foreach (var held in LockSystem.LockQuery.GetAllLocks()) yield return $"  {held}";
        }
    }
}
