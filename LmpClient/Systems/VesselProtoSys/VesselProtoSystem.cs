using LmpClient.Base;
using LmpClient.Diagnostics;
using LmpClient.Events;
using LmpClient.Extensions;
using LmpClient.Systems.KerbalSys;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.TimeSync;
using LmpClient.Systems.VesselDecoupleSys;
using LmpClient.Systems.VesselRemoveSys;
using LmpClient.Systems.VesselUndockSys;
using LmpClient.Utilities;
using LmpClient.VesselUtilities;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace LmpClient.Systems.VesselProtoSys
{
    /// <summary>
    /// This system handles the vessel loading into the game and sending our vessel structure to other players.
    /// </summary>
    public class VesselProtoSystem : MessageSystem<VesselProtoSystem, VesselProtoMessageSender, VesselProtoMessageHandler>
    {
        #region Fields & properties

        private static readonly HashSet<Guid> QueuedVesselsToSend = new HashSet<Guid>();

        public readonly HashSet<Guid> VesselsUnableToLoad = new HashSet<Guid>();

        public ConcurrentDictionary<Guid, VesselProtoQueue> VesselProtos { get; } = new ConcurrentDictionary<Guid, VesselProtoQueue>();

        /// <summary>
        /// When we heard of a vessel of another player for the first time
        /// </summary>
        private readonly ConcurrentDictionary<Guid, DateTime> _arrivals = new ConcurrentDictionary<Guid, DateTime>();

        //Tracks last broadcast drift count per vessel so identical drift states are not re-sent.
        private static readonly ConcurrentDictionary<Guid, int> LastBroadcastDriftPartCount =
            new ConcurrentDictionary<Guid, int>();

        //Per-tick cap for expensive ProtoVessel.Load work to avoid frame spikes.
        private const int MaxExpensiveReloadsPerTick = 2;

        public bool ProtoSystemReady => Enabled && FlightGlobals.ready && HighLogic.LoadedScene == GameScenes.FLIGHT &&
            FlightGlobals.ActiveVessel != null && !VesselCommon.IsSpectating;

        public VesselProtoEvents VesselProtoEvents { get; } = new VesselProtoEvents();

        public VesselRemoveSystem VesselRemoveSystem => VesselRemoveSystem.Singleton;

        #endregion

        #region Base overrides

        public override string SystemName { get; } = nameof(VesselProtoSystem);

        protected override bool ProcessMessagesInUnityThread => false;

        protected override void OnEnabled()
        {
            base.OnEnabled();

            GameEvents.onFlightReady.Add(VesselProtoEvents.FlightReady);
            GameEvents.onGameSceneLoadRequested.Add(VesselProtoEvents.OnSceneRequested);

            GameEvents.OnTriggeredDataTransmission.Add(VesselProtoEvents.TriggeredDataTransmission);
            GameEvents.OnExperimentStored.Add(VesselProtoEvents.ExperimentStored);
            ExperimentEvent.onExperimentReset.Add(VesselProtoEvents.ExperimentReset);

            PartEvent.onPartDecoupled.Add(VesselProtoEvents.PartDecoupled);
            PartEvent.onPartUndocked.Add(VesselProtoEvents.PartUndocked);
            PartEvent.onPartCoupled.Add(VesselProtoEvents.PartCoupled);

            WarpEvent.onTimeWarpStopped.Add(VesselProtoEvents.WarpStopped);
            GameEvents.onManeuverAdded.Add(VesselProtoEvents.ManeuverNodeAdded);
            GameEvents.onManeuverRemoved.Add(VesselProtoEvents.ManeuverNodeRemoved);
            
            SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, CheckVesselsToLoad));
            SetupRoutine(new RoutineDefinition(2500, RoutineExecution.Update, SendVesselDefinition));
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();

            GameEvents.onFlightReady.Remove(VesselProtoEvents.FlightReady);
            GameEvents.onGameSceneLoadRequested.Remove(VesselProtoEvents.OnSceneRequested);

            GameEvents.OnTriggeredDataTransmission.Remove(VesselProtoEvents.TriggeredDataTransmission);
            GameEvents.OnExperimentStored.Remove(VesselProtoEvents.ExperimentStored);
            ExperimentEvent.onExperimentReset.Remove(VesselProtoEvents.ExperimentReset);

            PartEvent.onPartDecoupled.Remove(VesselProtoEvents.PartDecoupled);
            PartEvent.onPartUndocked.Remove(VesselProtoEvents.PartUndocked);
            PartEvent.onPartCoupled.Remove(VesselProtoEvents.PartCoupled);

            WarpEvent.onTimeWarpStopped.Remove(VesselProtoEvents.WarpStopped);
            GameEvents.onManeuverAdded.Remove(VesselProtoEvents.ManeuverNodeAdded);
            GameEvents.onManeuverRemoved.Remove(VesselProtoEvents.ManeuverNodeRemoved);

            //This is the main system that handles the vesselstore so if it's disabled clear the store too
            VesselProtos.Clear();
            _arrivals.Clear();
            VesselsUnableToLoad.Clear();
            QueuedVesselsToSend.Clear();
            LastBroadcastDriftPartCount.Clear();
            LocalTopologyTracker.ClearAll();
        }

        #endregion

        #region Update routines

        /// <summary>
        /// Send the definition of our own vessel and the secondary vessels.
        /// </summary>
        private void SendVesselDefinition()
        {
            try
            {
                if (!ProtoSystemReady) return;

                if (ShouldBroadcastDriftFor(FlightGlobals.ActiveVessel))
                    MessageSender.SendVesselMessage(FlightGlobals.ActiveVessel, reason: "Part count drift (active vessel)");

                foreach (var vessel in VesselCommon.GetSecondaryVessels())
                {
                    if (ShouldBroadcastDriftFor(vessel))
                        MessageSender.SendVesselMessage(vessel, reason: "Part count drift (secondary vessel)");
                }
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Error in SendVesselDefinition {e}");
            }

        }

        /// <summary>
        /// Returns true only for new part-count drift states that have not been sent yet.
        /// </summary>
        private static bool ShouldBroadcastDriftFor(Vessel vessel)
        {
            if (vessel == null || vessel.protoVessel?.protoPartSnapshots == null) return false;

            var liveCount = vessel.parts.Count;
            var protoCount = vessel.protoVessel.protoPartSnapshots.Count;
            if (liveCount == protoCount) return false;

            //Concurrent map is used because entries may be cleared from message threads.
            if (LastBroadcastDriftPartCount.TryGetValue(vessel.id, out var lastSent) && lastSent == liveCount)
                return false;

            LastBroadcastDriftPartCount[vessel.id] = liveCount;
            return true;
        }

        /// <summary>
        /// Scenes where proto-swap is cheaper and safe; FLIGHT/TRACKSTATION keep full reloads.
        /// </summary>
        private static bool IsProtoSwapEligibleScene(GameScenes scene)
            => scene == GameScenes.SPACECENTER || scene == GameScenes.EDITOR;

        /// <summary>
        /// Whether a split that made this vessel, or took parts of it before the given time, is still to come here. It waits for the moment
        /// that we show of the vessel, and the others for our clock.
        /// </summary>
        public static bool SplitIsWaiting(Guid vesselId, double gameTime) =>
            VesselUndockSystem.Singleton.VesselUndocks.Values.Any(q => q.Any(u => u.NewVesselId == vesselId || u.VesselId == vesselId && u.GameTime <= gameTime)) ||
            VesselDecoupleSystem.Singleton.VesselDecouples.Values.Any(q => q.Any(d => d.NewVesselId == vesselId || d.VesselId == vesselId && d.GameTime <= gameTime));

        /// <summary>
        /// The vessels from which this one is still to split off here.
        /// </summary>
        public static IEnumerable<Guid> ParentsOfWaitingSplits(Guid vesselId) =>
            VesselUndockSystem.Singleton.VesselUndocks.Where(q => q.Value.Any(u => u.NewVesselId == vesselId)).Select(q => q.Key)
                .Concat(VesselDecoupleSystem.Singleton.VesselDecouples.Where(q => q.Value.Any(d => d.NewVesselId == vesselId)).Select(q => q.Key));

        /// <summary>
        /// First a vessel that has to be built again: what split off from it would be there twice. Then new ones: a kerbal that went outside
        /// would be nowhere between its vessel without it and the kerbal.
        /// </summary>
        private static int Turn(Guid vesselId, VesselProtoQueue versions) =>
            FlightGlobals.FindVessel(vesselId) == null ? 1 : versions.TryPeek(out var next) && next.ForceReload ? 0 : 2;

        /// <summary>
        /// Check vessels that must be loaded
        /// </summary>
        public void CheckVesselsToLoad()
        {
            if (HighLogic.LoadedScene < GameScenes.SPACECENTER) return;

            //Snapshot current scene for off-thread diagnostics.
            VesselSyncDiagnostics.NotifyScene(HighLogic.LoadedScene);

            try
            {
                // Merge queued kerbals first so vessel loads resolve crew entries correctly.
                if (KerbalSystem.Singleton != null && !KerbalSystem.Singleton.KerbalsToProcess.IsEmpty)
                {
                    KerbalSystem.Singleton.LoadKerbalsIntoGame();
                }

                if (!VesselProtoQueue.TakeWhetherSomethingCame()) return;

                var protoSwapEligible = IsProtoSwapEligibleScene(HighLogic.LoadedScene);
                var expensiveReloadsRemaining = MaxExpensiveReloadsPerTick;

                foreach (var keyVal in VesselProtos.Where(v => !v.Value.IsEmpty).OrderBy(v => Turn(v.Key, v.Value)))
                {
                    VesselProtoQueue.LookAgain();
                    if (!keyVal.Value.TryPeek(out var vesselProto)) continue;
                    if (vesselProto.GameTime > TimeSyncSystem.UniversalTime && !VesselCommon.IsCatchingUp(keyVal.Key)) continue;
                    VesselRemoveSystem.HandleReceivedRemovals();
                    //That can have been this vessel, and what we received of it
                    if (!VesselProtos.ContainsKey(keyVal.Key)) continue;

                    if (LmpClient.Systems.Agency.DockingCoordinator.AwaitsAnswer(keyVal.Key)) continue;

                    //Delay incoming proto applies briefly after local topology mutations.
                    if (LocalTopologyTracker.IsQuarantined(keyVal.Key, out var firstObservation))
                    {
                        if (firstObservation)
                        {
                            VesselSyncDiagnostics.LogDeferred(keyVal.Key, vesselName: null, parts: -1,
                                reason: "LocalTopologyTracker quarantine (Couple/Decouple/Undock within last 250 ms)");
                        }
                        continue;
                    }

                    //Decide swap-vs-reload before dequeue so expensive reloads can be rate-limited.
                    var existingVessel = FlightGlobals.FindVessel(vesselProto.VesselId);
                    if (existingVessel == null && HighLogic.LoadedSceneIsFlight)
                    {
                        //It may have split off another one. Both would have the same parts if we loaded it before that
                        VesselUndockSystem.Singleton.HandleReceivedUndocks();
                        VesselDecoupleSystem.Singleton.HandleReceivedDecouples();
                        existingVessel = FlightGlobals.FindVessel(vesselProto.VesselId);
                    }

                    //A split that came before this version may still be in the queue of its own system
                    VesselUndockSystem.Singleton.ReadReceivedUndocks();
                    VesselDecoupleSystem.Singleton.ReadReceivedDecouples();
                    if (SplitIsWaiting(vesselProto.VesselId, vesselProto.GameTime)) continue;

                    var willUseProtoSwap = protoSwapEligible && existingVessel != null && !vesselProto.ForceReload;

                    if (!willUseProtoSwap && expensiveReloadsRemaining <= 0)
                        continue;

                    keyVal.Value.TryDequeue(out _);

                    if (VesselRemoveSystem.VesselWillBeKilled(vesselProto.VesselId))
                    {
                        VesselSyncDiagnostics.LogDiscarded(vesselProto.VesselId, vesselName: null, parts: -1,
                            reason: "VesselRemoveSystem.VesselWillBeKilled returned true on drain (race vs network thread)");
                        //Recycle on the kill-list path too, otherwise the proto buffer
                        //leaks back to the pool only on the success branches below.
                        keyVal.Value.Recycle(vesselProto);
                        continue;
                    }

                    var forceReload = vesselProto.ForceReload;
                    var protoVessel = vesselProto.CreateProtoVessel();
                    var vesselId = vesselProto.VesselId;
                    keyVal.Value.Recycle(vesselProto);

                    var verboseErrors = !VesselsUnableToLoad.Contains(vesselId);
                    if (protoVessel == null)
                    {
                        //CreateProtoVessel already logged a discard reason.
                        VesselsUnableToLoad.Add(vesselId);
                        continue;
                    }
                    if (!protoVessel.Validate(verboseErrors))
                    {
                        VesselSyncDiagnostics.LogDiscarded(vesselId, SafeName(protoVessel),
                            SafePartCount(protoVessel),
                            reason: "ProtoVessel.Validate returned false");
                        VesselsUnableToLoad.Add(vesselId);
                        continue;
                    }
                    if (protoVessel.HasInvalidParts(verboseErrors))
                    {
                        VesselSyncDiagnostics.LogDiscarded(vesselId, SafeName(protoVessel),
                            SafePartCount(protoVessel),
                            reason: "ProtoVessel.HasInvalidParts returned true (one or more part definitions absent from local install)");
                        VesselsUnableToLoad.Add(vesselId);
                        continue;
                    }

                    VesselsUnableToLoad.Remove(vesselId);

                    if (willUseProtoSwap)
                    {
                        //SPACECENTER / EDITOR fast path: pointer-swap protoVessel without
                        //destroying the live Vessel. No reload event fires here -- the
                        //live Vessel was never touched, so any listener that did real
                        //work on reload would be running on a no-op. The flightState
                        //ProtoVessel list (the source-of-truth for save / scene
                        //transition) is updated to the fresh proto. If the in-place
                        //swap itself fails for any reason, fall through to the
                        //destructive path so we don't silently drop a wire update.
                        if (VesselLoader.UpdateProtoInPlace(existingVessel, protoVessel))
                        {
                            VesselSyncDiagnostics.LogProtoSwapped(vesselId, SafeName(protoVessel),
                                SafePartCount(protoVessel), SafeSituation(protoVessel));
                            continue;
                        }
                        VesselSyncDiagnostics.LogDiscarded(vesselId, SafeName(protoVessel),
                            SafePartCount(protoVessel),
                            reason: "UpdateProtoInPlace returned false (falling through to destructive reload)");
                    }

                    //Expensive path -- count it against the per-tick budget. We
                    //decrement even on Failed / UnchangedEarlyOut because the cost of
                    //ProtoVessel.Load was already paid by the time we know which
                    //outcome we got, and over-budget-failures are still wall-clock
                    //expensive.
                    expensiveReloadsRemaining--;

                    var outcome = VesselLoader.LoadVessel(protoVessel, forceReload);
                    VesselSyncDiagnostics.LogLoadOutcome(vesselId, SafeName(protoVessel),
                        SafePartCount(protoVessel), SafeSituation(protoVessel), outcome);
                    switch (outcome)
                    {
                        case VesselLoadOutcome.FreshlyLoaded:
                            LunaLog.Log($"[LMP]: Vessel {protoVessel.vesselID} loaded");
                            VesselLoadEvent.onLmpVesselLoaded.Fire(protoVessel.vesselRef);
                            break;
                        case VesselLoadOutcome.Reloaded:
                            LunaLog.Log($"[LMP]: Vessel {protoVessel.vesselID} reloaded");
                            VesselReloadEvent.onLmpVesselReloaded.Fire(protoVessel.vesselRef);
                            break;
                        case VesselLoadOutcome.UnchangedEarlyOut:
                            //Stock-matched early-out from LoadVesselIntoGame. Deliberately
                            //silent in KSP.log: no "reloaded" line and no VesselReloadEvent
                            //fire because nothing actually changed. The sync diagnostic
                            //still gets the UNCHANGED event above because "incoming wire
                            //update for an already-matched vessel" is a useful signal
                            //when reading the trace.
                            break;
                        case VesselLoadOutcome.Failed:
                            break;
                    }
                }
            }
            catch (Exception e)
            {
                VesselProtoQueue.LookAgain();
                LunaLog.LogError($"[LMP]: Error in CheckVesselsToLoad {e}");
            }
        }

        #endregion

        #region Public methods

        /// <summary>
        /// Sends a delayed vessel definition to the server.
        /// Call this method if you expect to do a lot of modifications to a vessel and you want to send it only once.
        /// <paramref name="reason"/> is forwarded to the server's craft create/remove audit log.
        /// Nothing is sent when <paramref name="isStillOurs"/> says no after the delay.
        /// </summary>
        public void DelayedSendVesselMessage(Guid vesselId, float delayInSec, bool forceReload = false, string reason = null, Func<bool> isStillOurs = null)
        {
            if (QueuedVesselsToSend.Contains(vesselId)) return;

            QueuedVesselsToSend.Add(vesselId);
            var publicationEpoch = LmpClient.Systems.Agency.VesselPublicationGuard.CaptureEpoch();
            CoroutineUtil.StartDelayedRoutine("QueueVesselMessageAsPartsChanged", () =>
            {
                QueuedVesselsToSend.Remove(vesselId);
                if (!LmpClient.Systems.Agency.VesselPublicationGuard.IsCurrent(publicationEpoch)) return;
                if (isStillOurs != null && !isStillOurs()) return;

                LunaLog.Log($"[LMP]: Sending delayed proto vessel {vesselId}");
                MessageSender.SendVesselMessage(FlightGlobals.FindVessel(vesselId), forceReload, reason);
            }, delayInSec);
        }

        public void HasArrived(Guid vesselId) => _arrivals.TryAdd(vesselId, DateTime.UtcNow);

        /// <summary>
        /// Who has the locks of a vessel, comes on another channel, and may not be here yet
        /// </summary>
        public bool HasJustArrived(Guid vesselId) => _arrivals.TryGetValue(vesselId, out var arrival) && (DateTime.UtcNow - arrival).TotalSeconds < 10;

        /// <summary>
        /// Forgets the versions of a vessel that were sent before parts came to it or left it
        /// </summary>
        public void DropOldVersions(Guid vesselId, Func<VesselProto, bool> isOld)
        {
            ReadAndHandleAllReceivedMessages();
            if (!VesselProtos.TryGetValue(vesselId, out var queue)) return;
            while (queue.TryPeek(out var version) && isOld(version))
            {
                queue.TryDequeue(out version);
                queue.Recycle(version);
            }
        }

        /// <summary>
        /// Loads what we have received for these vessels now, in this order, also when they were changed here a moment ago
        /// </summary>
        public void LoadReceivedVessels(params Guid[] vesselIds)
        {
            ReadAndHandleAllReceivedMessages();
            foreach (var vesselId in vesselIds) LocalTopologyTracker.RecordMutation(vesselId);
            foreach (var vesselId in vesselIds)
            {
                LocalTopologyTracker.ClearVessel(vesselId);
                //One call loads only a few vessels, and only one version of each
                for (var i = 0; i < 20 && VesselProtos.TryGetValue(vesselId, out var queue) && !queue.IsEmpty; i++)
                    CheckVesselsToLoad();
            }
        }

        /// <summary>
        /// Removes a vessel from the system
        /// </summary>
        public void RemoveVessel(Guid vesselId)
        {
            VesselProtos.TryRemove(vesselId, out _);
            //Drop the drift cache entry so a vessel re-created with the same id later
            //in the session (e.g. revert-to-launch from EDITOR, or a re-spawn after a
            //remote kill+resend) starts from a clean slate and the first legitimate
            //broadcast after the recreate isn't suppressed.
            LastBroadcastDriftPartCount.TryRemove(vesselId, out _);
            //A vessel id resurrected in the same session must not inherit a stale
            //"I just mutated locally" record from the previous incarnation, which
            //would suppress the first wire update on the new vessel.
            LocalTopologyTracker.ClearVessel(vesselId);

            //Best-effort name lookup so the trace stays human-readable; FindVessel
            //may have already returned null by the time we get here (e.g. when
            //RemoveVessel runs from the kill-vessel pipeline after the live
            //Vessel was destroyed).
            string vesselName = null;
            try { vesselName = FlightGlobals.FindVessel(vesselId)?.vesselName; } catch { /* swallow */ }
            VesselSyncDiagnostics.LogRemoved(vesselId, vesselName, reason: "VesselProtoSystem.RemoveVessel");
        }

        #endregion

        #region Diagnostic helpers

        /// <summary>
        /// Try/catch wrapper around <c>ProtoVessel.vesselName</c> so a half-loaded
        /// proto with a broken name field can't break the diagnostic write that
        /// is supposed to surface it. Returns null on failure; the writer
        /// substitutes its own placeholder.
        /// </summary>
        private static string SafeName(ProtoVessel proto)
        {
            try { return proto?.vesselName; }
            catch { return null; }
        }

        /// <summary>
        /// Try/catch wrapper around <c>ProtoVessel.protoPartSnapshots.Count</c>
        /// for the same reason as <see cref="SafeName"/>. Returns -1 on failure,
        /// which the writer renders as "?".
        /// </summary>
        private static int SafePartCount(ProtoVessel proto)
        {
            try { return proto?.protoPartSnapshots?.Count ?? -1; }
            catch { return -1; }
        }

        /// <summary>
        /// Try/catch wrapper around <c>ProtoVessel.situation</c>. Returns
        /// <see cref="Vessel.Situations.PRELAUNCH"/> as a benign fallback so
        /// the diagnostic write can never propagate a partial-proto exception.
        /// </summary>
        private static Vessel.Situations SafeSituation(ProtoVessel proto)
        {
            try { return proto?.situation ?? Vessel.Situations.PRELAUNCH; }
            catch { return Vessel.Situations.PRELAUNCH; }
        }

        #endregion
    }
}
