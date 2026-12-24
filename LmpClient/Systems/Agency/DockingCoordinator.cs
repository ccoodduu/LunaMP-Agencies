using System;
using System.Collections.Generic;
using System.Linq;
using LmpClient.Localization;
using LmpClient.Network;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselCoupleSys;
using LmpClient.Systems.VesselLockSys;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.Systems.VesselRemoveSys;
using LmpClient.VesselUtilities;
using LmpCommon.Agency;
using LmpCommon.Enums;
using UnityEngine;

namespace LmpClient.Systems.Agency
{
    public static class DockingCoordinator
    {
        [ThreadStatic] private static int replayDepth;
        [ThreadStatic] private static int localDepth;
        public static bool Enabled => AgencySystem.OwnershipEnabled || ToolingClient.Enabled;
        public static bool Replaying => replayDepth > 0;
        public static bool InDocking => localDepth > 0;
        private static PendingCouple pending;
        private static readonly Dictionary<string, DateTime> requests = new Dictionary<string, DateTime>();
        private const string InputLock = "LMP_AgencyDockPending";
        private const float SecondsBeforeNextTry = 10;
        // Longer than any connection lives without an answer
        private const float SecondsToAnswer = 60;
        private static DateTime nextTry;
        private sealed class PendingCouple
        {
            public Guid OperationId, GrantId, Source, Target, Survivor, Removed;
            public DateTime Deadline;
            public uint SurvivorPart, RemovedPart;
            public CoupleTrigger Trigger;
            public bool PhysicalComplete, Sent, DeferSerialization;
            public int ExpectedParts;
            /// <summary>What broke off since the docking, by vessel: how to tell the others after the docking</summary>
            public readonly Dictionary<Guid, Action> Fragments = new Dictionary<Guid, Action>();
        }
        public static IDisposable Replay()
        {
            replayDepth++;
            return new ReplayScope();
        }
        private sealed class ReplayScope : IDisposable { public void Dispose() { replayDepth--; } }

        internal static bool Enter(Part a, Part b, CoupleTrigger trigger, out bool entered, bool beginTransaction = true)
        {
            entered = false;
            if (!Enabled || Replaying) return true;
            if (!a || !b || !a.vessel || !b.vessel) return false;
            if (a.vessel.id == b.vessel.id)
            {
                if (!beginTransaction) { localDepth++; entered = true; }
                return true;
            }
            if (!Harmony.AgencyVesselDocking.Ready) return false;
            if (pending != null)
            {
                // One docking at a time. KSP tries this one again in the next frame
                if (!SamePair(a.vessel.id, b.vessel.id, pending.Source, pending.Target) || pending.Sent) return false;
                localDepth++; entered = true; return true;
            }
            if (VesselPublicationGuard.Pending || VesselCommon.IsSpectating || DateTime.UtcNow < nextTry) return false;
            var source = OwnVessel(a.vessel, b.vessel);
            if (!source || !AgencySystem.Singleton.CanControlVessel(source.id)) return false;
            var target = source == a.vessel ? b.vessel : a.vessel;
            var generic = trigger == CoupleTrigger.Kerbal || trigger == CoupleTrigger.Other;
            if (!IsPermitted(source, target, generic, out var grant)) return false;
            // FSM transitions also include passive capture/swap states. They need permission gating,
            // but only the concrete DockToVessel/Grapple call starts a physical transaction.
            if (!beginTransaction) { localDepth++; entered = true; return true; }
            var operation = Guid.NewGuid();
            if (!VesselPublicationGuard.Begin(operation)) return false;
            pending = new PendingCouple { OperationId = operation, GrantId = generic ? Guid.Empty : grant?.GrantId ?? Guid.Empty, Source = source.id, Target = target.id,
                Deadline = DateTime.UtcNow.AddSeconds(SecondsToAnswer), Trigger = trigger, DeferSerialization = generic, ExpectedParts = source.parts.Count + target.parts.Count };
            InputLockManager.SetControlLock(VesselLockSystem.BlockAllControls, InputLock);
            localDepth++; entered = true;
            Diagnostics.PlaytestDiagnostics.Write("client.dock.begin", () => $"operation={operation} source={source.id} target={target.id}");
            return true;
        }
        /// <summary>
        /// Whether the magnets of two ports may begin to pull. They would press both vessels together until the owner answers, each in its own
        /// game. Then one is suddenly inside the other, and both break.
        /// </summary>
        internal static bool MayApproach(Part a, Part b)
        {
            if (!AgencySystem.OwnershipEnabled || Replaying || pending != null || !a || !b || !a.vessel || !b.vessel || a.vessel == b.vessel) return true;
            var source = OwnVessel(a.vessel, b.vessel);
            return !source || DateTime.UtcNow >= nextTry && AgencySystem.Singleton.CanControlVessel(source.id) &&
                   IsPermitted(source, source == a.vessel ? b.vessel : a.vessel, false, out _);
        }
        private static Vessel OwnVessel(Vessel a, Vessel b)
        {
            var player = SettingsSystem.CurrentSettings.PlayerName;
            return LockSystem.LockQuery.ControlLockBelongsToPlayer(a.id, player) ? a : LockSystem.LockQuery.ControlLockBelongsToPlayer(b.id, player) ? b : null;
        }
        /// <summary>
        /// Asks the owner of the target when nobody did so yet
        /// </summary>
        private static bool IsPermitted(Vessel source, Vessel target, bool generic, out DockConsentSnapshot grant)
        {
            grant = null;
            if (AgencySystem.OwnershipEnabled && !AgencySystem.Singleton.OwnershipReady) return false;
            var ownership = AgencySystem.Singleton.GetOwnershipSnapshot();
            ownership.TryGetValue(target.id, out var targetOwner);
            if (generic && !AgencySystem.Singleton.CanControlVessel(target.id)) return false;
            var implicitPermission = !AgencySystem.OwnershipEnabled || generic || targetOwner == null || targetOwner.OwnerAgencyId == Guid.Empty || targetOwner.OwnerAgencyId == AgencySystem.Singleton.MyAgencyId;
            grant = AgencySystem.Singleton.GetDockRequests().FirstOrDefault(r => r.Status == DockConsentStatus.Granted && r.SourceVesselId == source.id && r.TargetVesselId == target.id && r.ExpiresUtcTicks > DateTime.UtcNow.Ticks);
            if (implicitPermission || grant != null) return true;

            var key = source.id + ":" + target.id;
            if (!requests.TryGetValue(key, out var until) || until < DateTime.UtcNow)
            {
                if (requests.Count >= 128) requests.Clear();
                requests[key] = DateTime.UtcNow.AddSeconds(35);
                AgencySystem.Singleton.MessageSender.RequestDock(source.id, target.id);
                ScreenMessages.PostScreenMessage(LocalizationContainer.AgencyMessageText.DockRequested, 5f, ScreenMessageStyle.UPPER_CENTER);
            }
            return false;
        }
        internal static void Exit(bool entered, Exception error)
        {
            if (!entered) return;
            localDepth--;
            if (error != null && pending != null) { ReportFailure(error.Message); return; }
            if (localDepth != 0 || pending == null || pending.Sent) return;
            if (!pending.PhysicalComplete) { ReportFailure("KSP did not dock"); return; }
            if (pending.DeferSerialization) return;
            PublishMergedVessel();
        }
        private static void PublishMergedVessel()
        {
            try
            {
                var survivor = FlightGlobals.FindVessel(pending.Survivor);
                if (!survivor || survivor.parts.Count != pending.ExpectedParts) throw new InvalidOperationException("Merged vessel topology differs");
                var buffer = new byte[VesselOwnershipPolicy.MaxMergedVesselBytes];
                VesselSerializer.SerializeVesselToArray(survivor.BackupVessel(), buffer, out var count);
                if (count <= 0 || count > buffer.Length) throw new InvalidOperationException("Merged vessel could not be serialized");
                var bytes = new byte[count]; Array.Copy(buffer, bytes, count);
                pending.Sent = true;
                VesselCoupleSystem.Singleton.MessageSender.SendVesselCouple(survivor.id, pending.SurvivorPart, pending.Removed, pending.RemovedPart, pending.Trigger, pending.OperationId, pending.GrantId, bytes);
            }
            catch (Exception e) { ReportFailure(e.Message); }
        }
        /// <summary>
        /// A docking without a merged vessel. The server refuses it and sends both vessels again
        /// </summary>
        private static void ReportFailure(string reason)
        {
            if (pending.Sent) return;
            LunaLog.LogWarning($"[AgencyOwnership] Docking of {pending.Source} to {pending.Target} failed: {reason}");
            pending.Sent = true;
            VesselCoupleSystem.Singleton.MessageSender.SendVesselCouple(pending.Target, 0, pending.Source, 0, pending.Trigger, pending.OperationId, pending.GrantId);
        }
        internal static bool BeforePartCouple(Part a, Part b, out bool entered)
        {
            entered = false;
            if (!Enabled || Replaying) return true;
            if (!a || !b || !a.vessel || !b.vessel) return false;
            if (a.vessel == b.vessel) return true;
            if (pending != null)
            {
                if (!SamePair(a.vessel.id, b.vessel.id, pending.Source, pending.Target)) return false;
                pending.Survivor = b.vessel.id; pending.Removed = a.vessel.id;
                return true;
            }
            // Generic coupling still needs atomic publication, only between controllable craft.
            var eva = a.vessel.isEVA || b.vessel.isEVA;
            if (!eva && (a.FindModuleImplementing<ModuleDockingNode>() != null || b.FindModuleImplementing<ModuleDockingNode>() != null ||
                a.FindModuleImplementing<ModuleGrappleNode>() != null || b.FindModuleImplementing<ModuleGrappleNode>() != null)) return false;
            if (!Enter(a, b, eva ? CoupleTrigger.Kerbal : CoupleTrigger.Other, out entered)) return false;
            pending.Survivor = b.vessel.id; pending.Removed = a.vessel.id;
            return true;
        }
        public static bool DeferCouple(Part from, Part to, Guid removed)
        {
            if (!Enabled || Replaying || pending == null) return false;
            pending.Survivor = from.vessel.id; pending.Removed = removed;
            pending.SurvivorPart = to.flightID; pending.RemovedPart = from.flightID; pending.PhysicalComplete = true;
            return true;
        }
        /// <summary>The answer of the server decides which version of these vessels is right</summary>
        private static Guid justDocked;
        private static DateTime othersKnowAt;
        /// <summary>
        /// The others get the merged vessel in one large message. Its small positions would overtake that, and be those of a vessel that is one
        /// for us and still two for them: theirs would be inside ours for a moment, and break. In space they go on along the orbit without news.
        /// </summary>
        internal static bool OthersMayNotKnow(Guid vessel) => vessel == justDocked && DateTime.UtcNow < othersKnowAt;
        internal static bool AwaitsAnswer(Guid vessel) => pending != null && (vessel == pending.Source || vessel == pending.Target);
        public static bool BeforeDestroy(Vessel vessel)
        {
            if (Replaying || pending == null || !vessel) return true;
            // The others hear of it when the server has answered
            return !AwaitsAnswer(vessel.id);
        }
        public static bool BeforeTopologyChange(bool undocking)
        {
            if (!Replaying && ToolingClient.Enabled && VesselPublicationGuard.Pending && pending == null && !ToolingClient.HasSplitPending)
            {
                ToolingClient.RecoveryDisconnect(LocalizationContainer.AgencyMessageText.DockEconomyChanged);
                return false;
            }
            if (Replaying || pending == null) return true;
            if (undocking)
            {
                ScreenMessages.PostScreenMessage(LocalizationContainer.AgencyMessageText.DockWait, 5f, ScreenMessageStyle.UPPER_CENTER);
                return false;
            }
            if (!ToolingClient.Enabled) return true;
            Abort(LocalizationContainer.AgencyMessageText.DockCraftChanged); return false;
        }
        internal static void AfterDecouple(Guid vessel, Action tellOthers)
        {
            if (pending != null) pending.Fragments[vessel] = tellOthers;
        }
        internal static void HandleStatus(DockConsentSnapshot status)
        {
            if (status.Status == DockConsentStatus.Granted)
                ScreenMessages.PostScreenMessage(LocalizationContainer.AgencyMessageText.DockApproved, 5f, ScreenMessageStyle.UPPER_CENTER);
            if (pending == null || status.OperationId != pending.OperationId) return;
            if (status.Status == DockConsentStatus.RecoveryRequired) { Abort(status.Reason ?? LocalizationContainer.AgencyMessageText.DockNotSaved); return; }
            if (status.Status == DockConsentStatus.Rejected) { Restore(status); return; }
            if (status.Status != DockConsentStatus.Completed) return;
            var accepted = pending;
            pending = null;
            // They waited for this answer, and would take the docked vessel away again
            VesselProtoSystem.Singleton.DropOldVersions(accepted.Survivor, v => !v.HasPart(accepted.RemovedPart));
            Release(accepted);
            var survivor = FlightGlobals.FindVessel(accepted.Survivor);
            if (survivor)
            {
                justDocked = accepted.Survivor;
                othersKnowAt = DateTime.UtcNow.AddSeconds(2);
                VesselCoupleEvents.CompleteAccepted(accepted.Survivor, accepted.Removed, accepted.Trigger);
                foreach (var fragment in accepted.Fragments.Where(f => FlightGlobals.FindVessel(f.Key)))
                {
                    // The split comes first, or the server takes the new vessel for a launch of our agency
                    fragment.Value();
                    VesselProtoSystem.Singleton.MessageSender.SendVesselMessage(FlightGlobals.FindVessel(fragment.Key), true, "Broke off during docking");
                }
                VesselProtoSystem.Singleton.MessageSender.SendVesselMessage(survivor, true, "Confirmed agency docking");
                return;
            }
            // Destroyed here before the answer came
            if (LockSystem.LockQuery.UnloadedUpdateLockBelongsToPlayer(accepted.Survivor, SettingsSystem.CurrentSettings.PlayerName))
            {
                VesselRemoveSystem.Singleton.MessageSender.SendVesselRemove(accepted.Survivor, false, "Destroyed");
                LockSystem.Singleton.ReleaseAllVesselLocks(null, accepted.Survivor, 0.5f);
                VesselCommon.RemoveVesselFromSystems(accepted.Survivor);
            }
            LockSystem.Singleton.ReleaseAllVesselLocks(null, accepted.Removed);
        }
        private static void Release(PendingCouple ended)
        {
            VesselPublicationGuard.Complete(ended.OperationId);
            InputLockManager.RemoveControlLock(InputLock);
            if (!HighLogic.LoadedSceneIsFlight) VesselLockSystem.Singleton.ReleaseLocksOfLeftFlight();
        }
        /// <summary>
        /// The server refused the docking. It sent both vessels as it has them before this answer, so put them back
        /// </summary>
        private static void Restore(DockConsentSnapshot status)
        {
            var refused = pending;
            pending = null;
            LunaLog.LogWarning($"[AgencyOwnership] The server refused the docking of {refused.Source} to {refused.Target}: {status.Reason}");
            nextTry = DateTime.UtcNow.AddSeconds(SecondsBeforeNextTry);

            var inFlight = FlightGlobals.ActiveVessel && (FlightGlobals.ActiveVessel.id == refused.Source || FlightGlobals.ActiveVessel.id == refused.Target);
            foreach (var fragment in refused.Fragments.Keys)
                VesselRemoveSystem.Singleton.KillVessel(fragment, false, "Broke off a vessel of a refused docking");

            // The merged vessel goes first: as long as it is here, KSP gives the parts of the other one new ids
            var merged = refused.Survivor == refused.Source ? refused.Source : refused.Target;
            var other = merged == refused.Source ? refused.Target : refused.Source;
            var exist = new[] { refused.Source, refused.Target }.Where(id => id == status.SourceVesselId || id == status.TargetVesselId).ToArray();
            if (exist.Length == 2)
                ScreenMessages.PostScreenMessage(string.Format(LocalizationContainer.AgencyMessageText.DockNotPossible, status.Reason), 10f, ScreenMessageStyle.UPPER_CENTER);
            // The two can be one on the server too, but the other one remained. So it replaces ours
            var ours = FlightGlobals.FindVessel(merged);
            if (ours && exist.Contains(other) && !exist.Contains(merged)) ours.id = other;
            VesselProtoSystem.Singleton.LoadReceivedVessels(merged, other);
            Release(refused);

            var own = exist.Select(id => FlightGlobals.FindVessel(id)).FirstOrDefault(v => v);
            if (inFlight && own && own != FlightGlobals.ActiveVessel)
            {
                if (!own.loaded) own.Load();
                FlightGlobals.ForceSetActiveVessel(own);
            }
            foreach (var gone in new[] { refused.Source, refused.Target }.Except(exist))
                VesselRemoveSystem.Singleton.KillVessel(gone, false, "Not on the server after a refused docking");
        }
        internal static void Tick()
        {
            if (pending == null) return;
            if (DateTime.UtcNow > pending.Deadline) { Abort(LocalizationContainer.AgencyMessageText.DockTimedOut); return; }
            if (pending.PhysicalComplete && !pending.Sent && localDepth == 0) PublishMergedVessel();
        }
        internal static void Clear()
        {
            pending = null; localDepth = 0; nextTry = default(DateTime); requests.Clear(); InputLockManager.RemoveControlLock(InputLock);
        }
        internal static void Abort(string reason)
        {
            VesselPublicationGuard.Reject();
            pending = null;
            Diagnostics.PlaytestDiagnostics.Write("client.dock.recovery", () => reason);
            NetworkConnection.Disconnect(reason);
            // Disconnect normally leaves flight running. Speculative topology must instead leave the universe.
            MainSystem.Singleton.ForceQuit = true;
        }
        private static bool SamePair(Guid a, Guid b, Guid c, Guid d) => (a == c && b == d) || (a == d && b == c);
    }
}


