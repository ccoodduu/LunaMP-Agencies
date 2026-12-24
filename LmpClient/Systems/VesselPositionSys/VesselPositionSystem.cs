using LmpClient.Base;
using LmpClient.Events;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.TimeSync;
using LmpClient.Systems.VesselCoupleSys;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.Systems.Warp;
using LmpClient.VesselUtilities;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Time;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Profiling;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace LmpClient.Systems.VesselPositionSys
{
    /// <summary>
    /// System that handle the received vessel update messages and also sends them
    /// </summary>
    public class VesselPositionSystem : MessageSystem<VesselPositionSystem, VesselPositionMessageSender, VesselPositionMessageHandler>
    {
        #region Fields & properties

        private static DateTime LastVesselUpdatesSentTime { get; set; } = LunaComputerTime.UtcNow;

        /// <summary>
        /// In real time. The steps are longer while the physics runs faster, but there are not more of them.
        /// </summary>
        private static double PhysicsStepMs => TimeSpan.FromSeconds(Time.fixedDeltaTime / WarpSystem.Singleton.SharedWarp.PhysicsRate).TotalMilliseconds;

        private static int UpdateIntervalLockedToUnity => (int)(Math.Floor(SettingsSystem.ServerSettings.VesselUpdatesMsInterval / PhysicsStepMs) * PhysicsStepMs);

        private static int SecondaryVesselUpdatesUpdateIntervalLockedToUnity => (int)(Math.Floor(SettingsSystem.ServerSettings.SecondaryVesselUpdatesMsInterval / PhysicsStepMs) * PhysicsStepMs);

        private static bool TimeToSendVesselUpdate => VesselCommon.PlayerVesselsNearby() ?
            (LunaComputerTime.UtcNow - LastVesselUpdatesSentTime).TotalMilliseconds > UpdateIntervalLockedToUnity :
            (LunaComputerTime.UtcNow - LastVesselUpdatesSentTime).TotalMilliseconds > SecondaryVesselUpdatesUpdateIntervalLockedToUnity;

        public bool PositionUpdateSystemReady => Enabled && FlightGlobals.ActiveVessel != null &&
                                         FlightGlobals.ready && FlightGlobals.ActiveVessel.loaded &&
                                         FlightGlobals.ActiveVessel.state != Vessel.State.DEAD &&
                                         FlightGlobals.ActiveVessel.vesselType != VesselType.Flag;

        public PositionEvents PositionEvents { get; } = new PositionEvents();

        public bool PositionUpdateSystemBasicReady => Enabled && PositionUpdateSystemReady || HighLogic.LoadedScene == GameScenes.TRACKSTATION;

        public static ConcurrentDictionary<Guid, VesselPositionUpdate> CurrentVesselUpdate { get; } =
            new ConcurrentDictionary<Guid, VesselPositionUpdate>();

        public static ConcurrentDictionary<Guid, PositionUpdateQueue> TargetVesselUpdateQueue { get; } =
            new ConcurrentDictionary<Guid, PositionUpdateQueue>();

        /// <summary>
        /// By player, so that all craft of one player are shown at the same moment. A craft that nobody owns has one of its own.
        /// </summary>
        private static readonly ConcurrentDictionary<string, PlaybackClock> Clocks = new ConcurrentDictionary<string, PlaybackClock>();

        /// <summary>How fast the time runs for everybody, in the last physics frame.</summary>
        private float _rate = 1;

        /// <summary>
        /// A clock that never jumps and that every thread can read.
        /// </summary>
        private static double RealTime => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

        private List<Vessel> SecondaryVesselsToUpdate { get; } = new List<Vessel>();
        private List<Vessel> AbandonedVesselsToUpdate { get; } = new List<Vessel>();

        private const TimingManager.TimingStage HandlePositionsStage = TimingManager.TimingStage.BetterLateThanNever;
        private const TimingManager.TimingStage SendPositionsStage = TimingManager.TimingStage.BetterLateThanNever;

        #endregion

        #region Base overrides

        public override string SystemName { get; } = nameof(VesselPositionSystem);

        protected override bool ProcessMessagesInUnityThread => false;

        protected override void OnEnabled()
        {
            base.OnEnabled();

            TimingManager.FixedUpdateAdd(HandlePositionsStage, HandleVesselUpdates);

            //Send the position updates after all the calculations are done. If you send it in the fixed update sometimes weird rubber banding appear (specially in space)
            TimingManager.LateUpdateAdd(SendPositionsStage, SendVesselPositionUpdates);

            //It's important that SECONDARY vessels send their position in the UPDATE as their parameters will NOT be updated on the fixed update if the are packed.
            //https://forum.kerbalspaceprogram.com/index.php?/topic/173885-packed-vessels-position-isnt-reliable-from-fixedupdate/
            SetupRoutine(new RoutineDefinition(SettingsSystem.ServerSettings.SecondaryVesselUpdatesMsInterval, RoutineExecution.LateUpdate, SendSecondaryVesselPositionUpdates));
            //SetupRoutine(new RoutineDefinition(SettingsSystem.ServerSettings.SecondaryVesselUpdatesMsInterval, RoutineExecution.LateUpdate, SendUnloadedSecondaryVesselPositionUpdates));

            WarpEvent.onTimeWarpStopped.Add(PositionEvents.WarpStopped);
            GameEvents.onVesselSwitching.Add(PositionEvents.OnVesselSwitching);
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();

            TimingManager.FixedUpdateRemove(HandlePositionsStage, HandleVesselUpdates);
            TimingManager.LateUpdateRemove(SendPositionsStage, SendVesselPositionUpdates);

            GameEvents.onVesselSwitching.Remove(PositionEvents.OnVesselSwitching);
            CurrentVesselUpdate.Clear();
            TargetVesselUpdateQueue.Clear();
            Clocks.Clear();
        }

        private void HandleVesselUpdates()
        {
            Profiler.BeginSample(nameof(HandleVesselUpdates));

            //The first position of a merged vessel would push the vessel, which is still without the other one here, into that one
            VesselCoupleSystem.Singleton.HandleReceivedCouplings();

            var now = RealTime;
            var rate = WarpSystem.Singleton.SharedWarp.PhysicsRate;
            foreach (var clock in Clocks)
            {
                if (rate != _rate) clock.Value.RateChanged(rate / _rate);
                clock.Value.Advance(now);
            }
            _rate = rate;

            foreach (var keyVal in CurrentVesselUpdate)
            {
                //We got the vessel, for example because its player left. Without this it would hang where that player had it last
                if (LockSystem.LockQuery.UpdateLockBelongsToPlayer(keyVal.Key, SettingsSystem.CurrentSettings.PlayerName) && !VesselHavePositionUpdatesQueued(keyVal.Key))
                    RemoveVessel(keyVal.Key);
                else
                    keyVal.Value.ApplyInterpolatedVesselUpdate();
            }

            Profiler.EndSample();
        }

        #endregion

        #region FixedUpdate methods

        /// <summary>
        /// Send the updates of our own vessel. We only send them after an interval specified.
        /// If the other player vessels are far we don't send them very often.
        /// </summary>
        private void SendVesselPositionUpdates()
        {
            Profiler.BeginSample(nameof(SendVesselPositionUpdates));

            if (PositionUpdateSystemReady && TimeToSendVesselUpdate && !VesselCommon.IsSpectating && !WarpSystem.Singleton.SharedWarp.StandsStill)
            {
                MessageSender.SendVesselPositionUpdate(FlightGlobals.ActiveVessel);
                LastVesselUpdatesSentTime = LunaComputerTime.UtcNow;
            }

            Profiler.EndSample();
        }

        #endregion

        #region Update methods

        /// <summary>
        /// Send updates for vessels that we own the update lock. And also send it for the abandoned ones
        /// </summary>
        private void SendSecondaryVesselPositionUpdates()
        {
            if (PositionUpdateSystemReady && !VesselCommon.IsSpectating)
            {
                SecondaryVesselsToUpdate.Clear();
                SecondaryVesselsToUpdate.AddRange(VesselCommon.GetSecondaryVessels());

                for (var i = 0; i < SecondaryVesselsToUpdate.Count; i++)
                {
                    //This is the case when you've got an update lock from a vessel that was controlled by a player in a future subspace.
                    //You don't need to send position updates for it as you're replaying them from the past
                    if (VesselHavePositionUpdatesQueued(SecondaryVesselsToUpdate[i].id))
                        continue;

                    MessageSender.SendVesselPositionUpdate(SecondaryVesselsToUpdate[i]);
                }
            }
        }

        /// <summary>
        /// Send updates for vessels that we own the update lock. And also send it for the abandoned ones
        /// </summary>
        private void SendUnloadedSecondaryVesselPositionUpdates()
        {
            if (PositionUpdateSystemBasicReady && !VesselCommon.IsSpectating)
            {
                AbandonedVesselsToUpdate.Clear();
                AbandonedVesselsToUpdate.AddRange(VesselCommon.GetUnloadedSecondaryVessels());

                for (var i = 0; i < AbandonedVesselsToUpdate.Count; i++)
                {
                    //This is the case when you've got an update lock from a vessel that was controlled by a player in a future subspace.
                    //You don't need to send position updates for it as you're replaying them from the past
                    if (VesselHavePositionUpdatesQueued(AbandonedVesselsToUpdate[i].id))
                        continue;

                    UpdateUnloadedVesselValues(AbandonedVesselsToUpdate[i]);
                    MessageSender.SendVesselPositionUpdate(AbandonedVesselsToUpdate[i]);
                }
            }
        }

        #endregion

        #region Public methods

        /// <summary>
        /// Forcefully updates a vessel position
        /// </summary>
        public void ForceUpdateVesselPosition(Guid vesselId)
        {
            if (CurrentVesselUpdate.TryGetValue(vesselId, out var posUpdate))
                posUpdate.UpdateVesselWithPositionData();
        }

        /// <summary>
        /// Checks if the given vessel id has position messages stored to be replayed
        /// </summary>
        public bool VesselHavePositionUpdatesQueued(Guid vesselId)
        {
            return TargetVesselUpdateQueue.TryGetValue(vesselId, out var positionQueue) && positionQueue.Count > 0 ||
                   CurrentVesselUpdate.TryGetValue(vesselId, out var current) && current.StillMoving;
        }

        /// <summary>
        /// Tells the clock of the player who updates this vessel that a message came. This runs on the thread of the network.
        /// </summary>
        internal static PlaybackClock HearFromOwner(VesselPositionMsgData msgData, out double progress)
        {
            var owner = LockSystem.LockQuery.GetPositionSender(msgData.VesselId) ?? msgData.VesselId.ToString();
            var velocity = new Vector3d(msgData.VelocityVector[0], msgData.VelocityVector[1], msgData.VelocityVector[2]).magnitude;
            var clock = Clocks.GetOrAdd(owner, _ => new PlaybackClock());
            progress = clock.Received(msgData.VesselId, msgData.GameTime, RealTime, velocity);
            return clock;
        }

        /// <summary>
        /// Which moment of its owner's game we show of this vessel. Everything else that is shown of the vessel should fit to it.
        /// False when it is not known, see <see cref="VesselPositionUpdate.ShownTime"/>.
        /// </summary>
        public static bool TryGetShownTime(Guid vesselId, out double shownTime)
        {
            shownTime = CurrentVesselUpdate.TryGetValue(vesselId, out var current) ? current.ShownTime : double.NaN;
            return !double.IsNaN(shownTime);
        }

        /// <summary>
        /// Whether something that happened to a vessel belongs to the moment that we show of it, or to one before. Never before the vessel split
        /// off here: it would find no vessel and be lost.
        /// </summary>
        public static bool IsDue(Guid vesselId, double gameTime) =>
            !VesselProtoSystem.ParentsOfWaitingSplits(vesselId).Any() &&
            (VesselCommon.IsCatchingUp(vesselId) || gameTime <= (TryGetShownTime(vesselId, out var shownTime) ? shownTime : TimeSyncSystem.UniversalTime));

        /// <summary>
        /// Removes a vessel from the system
        /// </summary>
        public void RemoveVessel(Guid vesselId)
        {
            CurrentVesselUpdate.TryRemove(vesselId, out _);
            TargetVesselUpdateQueue.TryRemove(vesselId, out _);
        }

        /// <summary>
        /// Force adjustment of interpolation times
        /// </summary>
        public void AdjustExtraInterpolationTimes()
        {
            //Remove the target of the current update so basically the interpolation is stopped and on the next frame we pick a new one
            foreach (var keyVal in CurrentVesselUpdate)
            {
                keyVal.Value.Target = null;
            }

            //Now cleanup the target dictionary of old positions
            foreach (var keyVal in TargetVesselUpdateQueue)
            {
                while (keyVal.Value.TryPeek(out var targetUpd) && PositionUpdateIsTooOld(targetUpd))
                    keyVal.Value.TryDequeue(out _);
            }
        }

        #endregion

        #region Private methods

        private static bool PositionUpdateIsTooOld(VesselPositionUpdate update)
        {
            return update.GameTimeStamp < TimeSyncSystem.UniversalTime - VesselCommon.PositionAndFlightStateMessageOffsetSec(update.PingSec);
        }

        /// <summary>
        /// Unloaded vessels don't update their lat/lon/alt and it's orbit params.
        /// As we have the unloadedupdate lock of that vessel we need to refresh those values manually
        /// </summary>
        private static void UpdateUnloadedVesselValues(Vessel vessel)
        {
            if (vessel.orbit != null)
            {
                vessel.UpdatePosVel();
                if (!vessel.LandedOrSplashed)
                {
                    if (vessel.orbitDriver) vessel.orbitDriver.UpdateOrbit();
                    vessel.mainBody.GetLatLonAltOrbital(vessel.orbit.pos, out vessel.latitude, out vessel.longitude, out vessel.altitude);
                }
            }
        }

        #endregion
    }
}
