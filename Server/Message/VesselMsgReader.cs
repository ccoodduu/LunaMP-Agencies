using Server.Agency;
using LmpCommon.Agency;
using LmpCommon.Maneuvers;
using Server.Diagnostics;
using ByteSizeLib;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Server;
using LmpCommon.Message.Types;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Message.Base;
using Server.Server;
using Server.System;
using Server.System.Vessel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Server.Message
{
    public class VesselMsgReader : ReaderBase
    {
        public override void HandleMessage(ClientStructure client, IClientMessageBase message)
        {
            var messageData = message.Data as VesselBaseMsgData;
            _answeredSplit = Guid.Empty; // every path below, including these early refusals, answers a split at most once
            if (!AgencyEconomyStore.MayPublish(client)) { DropVessel(client, messageData, "Publication is blocked."); return; }
            if ((VesselOwnershipSystem.Enabled || AgencyEconomyStore.ToolingEnabled) && (VesselOwnershipSystem.IsRejected(client) || !AgencyVesselMap.Ready || (messageData != null && AgencyVesselMap.IsAbsorbed(messageData.VesselId) && messageData.VesselMessageType != VesselMessageType.Couple))) { DropVessel(client, messageData, "Split was rejected by the server."); return; }
            switch (messageData?.VesselMessageType)
            {
                case VesselMessageType.Sync:
                    HandleVesselsSync(client, messageData);
                    message.Recycle();
                    break;
                case VesselMessageType.Proto:
                    HandleVesselProtoAnswered(client, messageData);
                    break;
                case VesselMessageType.Remove:
                    HandleVesselRemove(client, messageData);
                    break;
                case VesselMessageType.Position:
                    MissionWatcher.Moved(client, (VesselPositionMsgData)messageData);
                    FirstMissionSystem.Moved((VesselPositionMsgData)messageData);
                    MessageQueuer.RelayMessage<VesselSrvMsg>(client, messageData);
                    if (client.Subspace == WarpContext.LatestSubspace.Id)
                        VesselDataUpdater.WritePositionDataToFile(messageData);
                    break;
                case VesselMessageType.Flightstate:
                    MessageQueuer.RelayMessage<VesselSrvMsg>(client, messageData);
                    VesselDataUpdater.WriteFlightstateDataToFile(messageData);
                    break;
                case VesselMessageType.Update:
                    MissionWatcher.Updated(client, (VesselUpdateMsgData)messageData);
                    FirstMissionSystem.Updated(client, (VesselUpdateMsgData)messageData);
                    VesselDataUpdater.WriteUpdateDataToFile(messageData);
                    MessageQueuer.RelayMessage<VesselSrvMsg>(client, messageData);
                    break;
                case VesselMessageType.Resource:
                    VesselDataUpdater.WriteResourceDataToFile(messageData);
                    MessageQueuer.RelayMessage<VesselSrvMsg>(client, messageData);
                    break;
                case VesselMessageType.PartSyncField:
                    VesselDataUpdater.WritePartSyncFieldDataToFile(messageData);
                    MessageQueuer.RelayMessage<VesselSrvMsg>(client, messageData);
                    break;
                case VesselMessageType.PartSyncUiField:
                    VesselDataUpdater.WritePartSyncUiFieldDataToFile(messageData);
                    MessageQueuer.RelayMessage<VesselSrvMsg>(client, messageData);
                    break;
                case VesselMessageType.PartSyncCall:
                case VesselMessageType.Eva:
                    MessageQueuer.RelayMessage<VesselSrvMsg>(client, messageData);
                    break;
                case VesselMessageType.FlightPlan:
                    var plan = (VesselFlightPlanMsgData)messageData;
                    if (!PlannedManeuver.IsValid(plan.Maneuvers) || !VesselOwnershipSystem.CanControl(client, plan.VesselId)) break;
                    VesselDataUpdater.WriteFlightPlanDataToFile(plan);
                    MessageQueuer.RelayMessage<VesselSrvMsg>(client, messageData);
                    break;
                case VesselMessageType.ActionGroup:
                    VesselDataUpdater.WriteActionGroupDataToFile(messageData);
                    MessageQueuer.RelayMessage<VesselSrvMsg>(client, messageData);
                    break;
                case VesselMessageType.Fairing:
                    VesselDataUpdater.WriteFairingDataToFile(messageData);
                    MessageQueuer.RelayMessage<VesselSrvMsg>(client, messageData);
                    break;
                // A refused Decouple/Undock below returns silently: it carries no operation id. The child proto that follows on the same
                // reliable-ordered channel finds no pending split and is answered with a failed Split result (see AnswerSplit).
                case VesselMessageType.Decouple:
                    if (VesselOwnershipSystem.Enabled || AgencyEconomyStore.ToolingEnabled) { var split=(VesselDecoupleMsgData)messageData; lock(AgencyVesselMap.TransactionGate) if(!VesselOwnershipSystem.CanControl(client,split.VesselId) || !AgencyVesselMap.RestoreSplit(split.VesselId,split.NewVesselId,0,split.PartFlightId,null,client.UniqueIdentifier,client.ConnectionTime.Ticks)) return; VesselOwnershipSystem.Changed(); }
                    CouplingSystem.VesselSplit(client, messageData.VesselId, ((VesselDecoupleMsgData)messageData).NewVesselId);
                    if (!AgencyEconomyStore.ToolingEnabled) MessageQueuer.RelayMessage<VesselSrvMsg>(client, messageData);
                    break;
                case VesselMessageType.Couple:
                    HandleVesselCouple(client, messageData);
                    break;
                case VesselMessageType.Undock:
                    if (VesselOwnershipSystem.Enabled || AgencyEconomyStore.ToolingEnabled) { var split=(VesselUndockMsgData)messageData; lock(AgencyVesselMap.TransactionGate) if(!VesselOwnershipSystem.CanControl(client,split.VesselId) || !AgencyVesselMap.RestoreSplit(split.VesselId,split.NewVesselId,split.DockedInfoRootPartUId,split.PartFlightId,null,client.UniqueIdentifier,client.ConnectionTime.Ticks)) return; VesselOwnershipSystem.Changed(); }
                    CouplingSystem.VesselSplit(client, messageData.VesselId, ((VesselUndockMsgData)messageData).NewVesselId);
                    if (!AgencyEconomyStore.ToolingEnabled) MessageQueuer.RelayMessage<VesselSrvMsg>(client, messageData);
                    break;
                default:
                    throw new NotImplementedException("Vessel message type not implemented");
            }
        }

        private static void HandleVesselRemove(ClientStructure client, VesselBaseMsgData message)
        {
            var data = (VesselRemoveMsgData)message;
            if (CouplingSystem.IsWaiting(data.VesselId)) return;
            // A launch recovers what stands in its way.
            LaunchesUnderWay.PieceComes(client.PlayerName);
            if (data.Reason == "Recovered" && VesselOwnershipSystem.CanControl(client, data.VesselId)) FirstMissionSystem.Recovered(client, data.VesselId);
            if (data.Reason == "Destroyed" && VesselOwnershipSystem.CanControl(client, data.VesselId)) FirstMissionSystem.Destroyed(data.VesselId);
            FirstMissionSystem.Forget(data.VesselId);
            // A piece of a broken craft can be gone before its definition was sent. That does not come any more.
            AgencyVesselMap.CancelPendingSplits(client.UniqueIdentifier, client.ConnectionTime.Ticks, data.VesselId);
            // Authorization is checked per id under the removal gate; every mode removes through the central service.
            VesselRemovalService.Remove(new[] { data.VesselId }, data.Reason, VesselRemovalMode.Ordinary, client, new VesselRemovalOptions
            {
                Permanent = data.AddToKillList, ClientKillList = data.AddToKillList, Original = data, Target = VesselRemoveTarget.OtherClients,
                Authorize = id => VesselOwnershipSystem.CanControl(client, id) && !(LockSystem.LockQuery.ControlLockExists(id) && !LockSystem.LockQuery.ControlLockBelongsToPlayer(id, client.PlayerName)) ? null : "Removal is not permitted."
            });
        }

        // Owner of "every split child proto gets exactly one Split result". A refused Decouple/Undock is not answered where it is
        // refused (it has no operation id); the child proto follows on the same reliable-ordered channel and is answered here.
        // Every refusal is RecoveryRequired: the client already split locally, so it must reconnect rather than carry on desynced.
        [ThreadStatic] private static Guid _answeredSplit;

        private static void AnswerSplit(ClientStructure client, VesselProtoMsgData msgData, EconomyResult result)
        {
            if (_answeredSplit == msgData.EconomySplitOperationId) return;
            _answeredSplit = msgData.EconomySplitOperationId;
            result.Operation = EconomyOperation.Split; result.RequestId = msgData.EconomySplitOperationId; result.VesselId = msgData.VesselId;
            AgencyEconomyStore.SendResult(client, result);
        }

        private static void RejectSplit(ClientStructure client, VesselBaseMsgData message, string reason)
        {
            var msgData = message as VesselProtoMsgData;
            if (msgData == null || !AgencyEconomyStore.ToolingEnabled || msgData.EconomySplitOperationId == Guid.Empty || _answeredSplit == msgData.EconomySplitOperationId) return;
            PlaytestDiagnostics.Write("vessel.split.reject", () => $"{PlaytestDiagnostics.Client(client)} vessel={msgData.VesselId} operation={msgData.EconomySplitOperationId} reason={reason}");
            // A pending split left behind would pin its parent forever.
            try { AgencyVesselMap.CancelPendingSplits(client.UniqueIdentifier, client.ConnectionTime.Ticks, msgData.VesselId); }
            catch (Exception e) { LunaLog.Warning($"Could not cancel the pending split of {msgData.VesselId}: {e.Message}"); }
            AnswerSplit(client, msgData, new EconomyResult { Success = false, RecoveryRequired = true, Reason = reason });
        }

        private static void DropVessel(ClientStructure client, VesselBaseMsgData message, string reason)
        {
            // Nobody else sees this craft from now on.
            if (message is VesselProtoMsgData) LunaLog.Warning($"Dropped vessel {message.VesselId} from {client.PlayerName}: {reason}");
            if (message is VesselCoupleMsgData couple) VesselOwnershipSystem.Refuse(client, couple, reason);
            RejectSplit(client, message, reason);
        }

        private static void HandleVesselProtoAnswered(ClientStructure client, VesselBaseMsgData message)
        {
            var msgData = (VesselProtoMsgData)message;
            // A throw after the split committed still answers failure: the client reconnects into the committed state.
            try
            {
                var isNew = !VesselStoreSystem.VesselExists(msgData.VesselId);
                if (isNew) LaunchesUnderWay.VesselComes(client.PlayerName);
                HandleVesselProto(client, message);
                if (isNew) LaunchesUnderWay.VesselIsThere(client.PlayerName);
                if (isNew) FirstMissionSystem.NewVessel(client, msgData);
            }
            catch (Exception e)
            {
                // A failed send must not mask the original exception.
                try { RejectSplit(client, msgData, "Split failed on the server: " + e.Message); }
                catch (Exception sendFailure) { LunaLog.Warning($"Could not answer the failed split of {msgData.VesselId}: {sendFailure.Message}"); }
                throw;
            }
            // Any return path that did not answer an operation-carrying proto still must.
            RejectSplit(client, msgData, "Split was rejected by the server.");
        }

        private static void HandleVesselProto(ClientStructure client, VesselBaseMsgData message)
        {
            var msgData = (VesselProtoMsgData)message;

            if (AgencyVesselMap.IsDeleted(msgData.VesselId) || VesselContext.RemovedVessels.ContainsKey(msgData.VesselId))
            {
                PlaytestDiagnostics.Write("vessel.proto.reject", () => $"{PlaytestDiagnostics.Client(client)} vessel={msgData.VesselId} reason=removed");
                DropVessel(client, msgData, "Split vessel was removed.");
                return;
            }

            if (msgData.NumBytes == 0)
            {
                PlaytestDiagnostics.Write("vessel.proto.reject", () => $"{PlaytestDiagnostics.Client(client)} vessel={msgData.VesselId} reason=empty");
                LunaLog.Warning($"Received a vessel with 0 bytes ({msgData.VesselId}) from {client.PlayerName}.");
                DropVessel(client, msgData, "Split vessel data was empty.");
                return;
            }

            // The sender has not heard of the docking yet. The parts come with the other vessel.
            if (CouplingSystem.IsWaiting(msgData.VesselId) || CouplingSystem.HasJustDocked(msgData.VesselId)) return;

            var vesselText = Encoding.UTF8.GetString(msgData.Data, 0, msgData.NumBytes);
            if (BringsNothing(client, msgData.VesselId, vesselText))
            {
                LunaLog.Debug($"Ignored a copy of vessel {msgData.VesselId} from {client.PlayerName}. It belongs to another player.");
                return;
            }
            // The pilot split it off and has not sent it yet. Who climbed in meanwhile is news for the others, but the vessel comes from the pilot.
            if (!VesselStoreSystem.VesselExists(msgData.VesselId) && LockSystem.LockQuery.VesselBelongsToAnotherPlayer(msgData.VesselId, client.PlayerName) &&
                !CouplingSystem.HasSplitOff(client, msgData.VesselId))
            {
                MessageQueuer.RelayMessage<VesselSrvMsg>(client, msgData);
                return;
            }
            if (CouplingSystem.RefuseWithoutDocked(client, msgData.VesselId, vesselText)) return;
            var completedSplitParent = Guid.Empty;
            global::Server.System.Vessel.Classes.Vessel launched = null;
            if(AgencyVesselMap.AgencyRulesActive)
            {
                lock(AgencyVesselMap.TransactionGate)
                {
                    if(!AgencyVesselMap.Ready || AgencyEconomyStore.ToolingEnabled && !AgencyEconomyStore.Ready || AgencyVesselMap.IsAbsorbed(msgData.VesselId) || AgencyVesselMap.IsDeleted(msgData.VesselId) || VesselContext.RemovedVessels.ContainsKey(msgData.VesselId)) { DropVessel(client, msgData, "Split vessel is unavailable."); return; }
                    global::Server.System.Vessel.Classes.Vessel parsed;
                    try { parsed=new global::Server.System.Vessel.Classes.Vessel(vesselText); } catch (Exception e) { LunaLog.Warning($"Unreadable vessel: {e}"); DropVessel(client, msgData, "Split vessel data is invalid."); return; }
                    if(!Guid.TryParse(parsed.Fields.GetSingle("pid")?.Value,out var parsedId) || parsedId!=msgData.VesselId) { DropVessel(client, msgData, "Split vessel id does not match."); return; }
                    // The decouple/undock announcement was refused (parent deleted, not controlled, boundary unknown), so this child has no pending split. Fail it here, not as a launch.
                    if (AgencyEconomyStore.ToolingEnabled && msgData.EconomySplitOperationId != Guid.Empty && AgencyVesselMap.PendingSplitParent(msgData.VesselId) == Guid.Empty) { DropVessel(client, msgData, "Split was not accepted by the server."); return; }
                    if (!VesselStoreSystem.VesselExists(msgData.VesselId) && !AgencyEconomyStore.ValidateTradeEntitlement(client.AgencyId, msgData.TradeEntitlementId, parsed, msgData.EconomyLaunchId)) { DropVessel(client, msgData, "Split vessel is not entitled."); return; }
                    if(global::Server.Settings.Structures.GeneralSettings.SettingsStore.ModControl && parsed.Parts.GetAllValues().Select(p=>p.Fields.GetSingle("name").Value).Except(ModFileSystem.ModControl.AllowedParts).Any()) { DropVessel(client, msgData, "Split vessel uses disallowed parts."); return; }
                    if (AgencyEconomyStore.ToolingEnabled && AgencyVesselMap.IsSplitParent(msgData.VesselId)) { DropVessel(client, msgData, "Split vessel is already a split parent."); return; }
                    var topologyChild=AgencyVesselMap.IsPendingSplit(msgData.VesselId) || AgencyVesselMap.Get(msgData.VesselId)!=null;
                    if (AgencyEconomyStore.ToolingEnabled && (VesselStoreSystem.VesselExists(msgData.VesselId) || AgencyVesselMap.IsPendingSplit(msgData.VesselId)) && !AgencyEconomyStore.UpdateCargoBindings(msgData.VesselId, AgencyVesselMap.PartIds(parsed), msgData.EconomyCargo)) { DropVessel(client, msgData, "Split cargo does not match."); return; }
                    var splitParent = AgencyVesselMap.PendingSplitParent(msgData.VesselId);
                    if (splitParent != Guid.Empty && !AgencyVesselMap.SplitBelongsTo(msgData.VesselId, client.UniqueIdentifier, client.ConnectionTime.Ticks)) { DropVessel(client, msgData, "Split belongs to another session."); return; }
                    if (splitParent != Guid.Empty && !VesselOwnershipSystem.CanControl(client, splitParent)) { DropVessel(client, msgData, "Split parent is not controlled."); return; }
                    if (AgencyEconomyStore.ToolingEnabled && splitParent != Guid.Empty && msgData.EconomySplitOperationId == Guid.Empty) { DropVessel(client, msgData, "Split operation is missing."); return; }
                    if(!AgencyVesselMap.ResolveSplit(msgData.VesselId,AgencyVesselMap.PartIds(parsed),vesselText,msgData.EconomySplitParentData.Length == 0 ? null : Encoding.UTF8.GetString(msgData.EconomySplitParentData)))
                    {
                        AgencyVesselMap.CancelPendingSplits(client.UniqueIdentifier, client.ConnectionTime.Ticks, msgData.VesselId);
                        DropVessel(client, msgData, "Split topology does not match authoritative participants.");
                        return;
                    }
                    if (AgencyEconomyStore.ToolingEnabled && splitParent != Guid.Empty) completedSplitParent = splitParent;
                    var existing=VesselStoreSystem.VesselExists(msgData.VesselId);
                    if (AgencyEconomyStore.ToolingEnabled && !existing && !topologyChild)
                    {
                        var registration = msgData.EconomyParentVesselId != Guid.Empty || !string.IsNullOrEmpty(msgData.EconomyEvaCrew) ? AgencyEconomyStore.RegisterEva(client, msgData, vesselText, parsed) : AgencyEconomyStore.Register(client, msgData, vesselText, parsed);
                        AgencyEconomyStore.SendResult(client, registration);
                        if (!registration.Success)
                        {
                            PlaytestDiagnostics.Write("vessel.proto.reject", () => $"{PlaytestDiagnostics.Client(client)} vessel={msgData.VesselId} reason=registration detail={registration.Reason}");
                            LunaLog.Warning($"Dropped vessel {msgData.VesselId} from {client.PlayerName}: registration rejected ({registration.Reason}).");
                            return;
                        }
                    }
                    if(!existing) AgencyVesselMap.RegisterNew(msgData.VesselId,client.AgencyId);
                    if (AgencyEconomyStore.ToolingEnabled && !AgencyEconomyStore.ValidatePublishedParts(msgData.VesselId, parsed)) { DropVessel(client, msgData, "Split parts do not match the published craft."); return; }
                    // At the actual store write: a crew name leaving a stored craft may be about to board EVA.
                    if (existing) AgencyEconomyStore.RecordCrewDepartures(client, msgData.VesselId, parsed);
                    VesselDataUpdater.KeepFlightPlan(msgData.VesselId, parsed);
                    VesselStoreSystem.CurrentVessels[msgData.VesselId]=parsed;
                    CouplingSystem.VesselStored(msgData.VesselId, parsed);
                    VesselDataUpdater.KeepCrewOutside(msgData.VesselId, parsed);
                    if(!existing && !topologyChild)
                    {
                        launched=parsed;
                        var agency=AgencySystem.GetAgency(client.AgencyId);
                        if(agency!=null) { bool counted;lock(agency.Lock) { counted=agency.CountedVesselIds.Add(msgData.VesselId);if(counted) agency.VesselsLaunched++; } if(counted) { AgencyStore.PersistAgency(agency);AgencyNetwork.BroadcastUpsert(agency); } }
                        CraftCreationAndRemovalLog.LogCreated(msgData.VesselId,CraftCreationAndRemovalLog.ExtractVesselName(vesselText),client.PlayerName,msgData.Reason);
                    }
                }
                if (launched != null) AgencyLaunchSiteStore.ClaimAtLaunch(client.AgencyId, launched);
                AgencyNetwork.BroadcastVesselMapEntry(msgData.VesselId,AgencyVesselMap.Get(msgData.VesselId)?.OwnerAgencyId??Guid.Empty);
                if (completedSplitParent != Guid.Empty)
                {
                    MessageQueuer.RelayMessage<VesselSrvMsg>(client, CreateProto(completedSplitParent, msgData.EconomySplitParentData, "Authoritative split parent"));
                    msgData.ForceReload = true;
                }
                MessageQueuer.RelayMessage<VesselSrvMsg>(client,msgData);
                if (AgencyEconomyStore.ToolingEnabled)
                {
                    AgencyEconomyStore.Broadcast();
                    if (msgData.EconomySplitOperationId != Guid.Empty) AnswerSplit(client, msgData, new EconomyResult { Success = true });
                }
                return;
            }
            var isNewVessel = !VesselStoreSystem.VesselExists(msgData.VesselId);
            PlaytestDiagnostics.Write("vessel.proto", () => $"{PlaytestDiagnostics.Client(client)} vessel={msgData.VesselId} firstSeen={isNewVessel} bytes={msgData.NumBytes}", true);
            if (isNewVessel)
            {
                LunaLog.Debug($"Saving vessel {msgData.VesselId} ({ByteSize.FromBytes(msgData.NumBytes).KiloBytes} KB) from {client.PlayerName}.");

                // Leaderboard: count this vessel toward the launching agency,
                // but only the first time we see it. CountedVesselIds keeps
                // the increment idempotent across re-syncs and crashes.
                var agency = global::Server.Agency.AgencySystem.GetAgency(client.AgencyId);
                if (agency != null)
                {
                    bool counted;
                    lock (agency.Lock)
                    {
                        counted = agency.CountedVesselIds.Add(msgData.VesselId);
                        if (counted) agency.VesselsLaunched++;
                    }
                    PlaytestDiagnostics.Write("vessel.ownership", () => $"agency={agency.Id} vessel={msgData.VesselId} counted={counted} result=assigned");
                    if (counted)
                    {
                        global::Server.Agency.AgencyStore.PersistAgency(agency);
                        global::Server.Agency.AgencyNetwork.BroadcastUpsert(agency);
                    }

                    // Record vessel→agency for the per-agency CommNet filter.
                    global::Server.Agency.AgencyVesselMap.Set(msgData.VesselId, agency.Id);
                    global::Server.Agency.AgencyNetwork.BroadcastVesselMapEntry(msgData.VesselId, agency.Id);
                    if (AgencyLaunchSiteStore.ClaimsEnabled) AgencyLaunchSiteStore.ClaimAtLaunch(agency.Id, new global::Server.System.Vessel.Classes.Vessel(vesselText));
                }
                // Audit-log first-time vessel registrations. Use the raw config-node text to pull
                // the name out cheaply without allocating another Vessel instance here - the
                // authoritative parse still happens inside VesselDataUpdater below.
                var vesselName = CraftCreationAndRemovalLog.ExtractVesselName(vesselText);
                CraftCreationAndRemovalLog.LogCreated(msgData.VesselId, vesselName, client.PlayerName, msgData.Reason);
            }

            VesselDataUpdater.RawConfigNodeInsertOrUpdate(msgData.VesselId, vesselText, isNewVessel);
            MessageQueuer.RelayMessage<VesselSrvMsg>(client, msgData);
        }

        /// <summary>
        /// Who controls a vessel decides about it. After a docking, for example, the other one also sends the merged vessel,
        /// and that copy can be older. It only counts when it has other parts, or a kerbal who came aboard
        /// </summary>
        private static bool BringsNothing(ClientStructure client, Guid vesselId, string vesselText)
        {
            if (!LockSystem.LockQuery.VesselBelongsToAnotherPlayer(vesselId, client.PlayerName) ||
                !VesselStoreSystem.CurrentVessels.TryGetValue(vesselId, out var stored)) return false;

            global::Server.System.Vessel.Classes.Vessel copy;
            try { copy = new global::Server.System.Vessel.Classes.Vessel(vesselText); }
            catch (Exception) { return false; } // Reported where the vessel is stored
            return new HashSet<uint>(AgencyVesselMap.PartIds(stored)).SetEquals(AgencyVesselMap.PartIds(copy)) && !Crew(copy).Except(Crew(stored)).Any();
        }

        private static IEnumerable<string> Crew(global::Server.System.Vessel.Classes.Vessel vessel) =>
            vessel.Parts.GetAllValues().SelectMany(p => p.Fields.GetAll()).Where(f => f.Key == "crew").Select(f => f.Value);

        /// <summary>
        /// Looks up a vessel's display name from the in-memory store. Returns <c>null</c> if the
        /// vessel is not present or the name field is missing/malformed.
        /// </summary>
        private static string TryGetVesselName(Guid vesselId)
        {
            if (!VesselStoreSystem.CurrentVessels.TryGetValue(vesselId, out var vessel))
                return null;

            try
            {
                return vessel.Fields.GetSingle("name")?.Value;
            }
            catch
            {
                return null;
            }
        }

        private static void HandleVesselsSync(ClientStructure client, VesselBaseMsgData message)
        {
            var msgData = (VesselSyncMsgData)message;

            // A vessel that just docked is part of another one in the games already. A second one there would tear both apart.
            var allVessels = VesselStoreSystem.CurrentVessels.Keys.Where(id => !CouplingSystem.IsWaiting(id)).ToList();

            //Here we only remove the vessels that the client ALREADY HAS so we only send the vessels they DON'T have
            for (var i = 0; i < msgData.VesselsCount; i++)
                allVessels.Remove(msgData.VesselIds[i]);

            var vesselsToSend = allVessels;
            foreach (var vesselId in vesselsToSend)
            {
                var vesselData = VesselStoreSystem.GetVesselInConfigNodeFormat(vesselId);
                if (vesselData.Length > 0)
                {
                    var protoMsg = ServerContext.ServerMessageFactory.CreateNewMessageData<VesselProtoMsgData>();
                    var vesselBytes = Encoding.UTF8.GetBytes(vesselData);
                    protoMsg.Data = vesselBytes;
                    protoMsg.NumBytes = vesselBytes.Length;
                    protoMsg.VesselId = vesselId;

                    MessageQueuer.SendToClient<VesselSrvMsg>(client, protoMsg);
                }
            }

            if (allVessels.Count > 0)
                LunaLog.Debug($"Sending {client.PlayerName} {vesselsToSend.Count} vessels");
        }

        /// <summary>
        /// Replaces the vessel in the game of this player by the one of the server. Returns false when the server does not have it
        /// </summary>
        internal static bool SendStoredVessel(ClientStructure client, Guid vesselId)
        {
            var text = VesselStoreSystem.GetVesselInConfigNodeFormat(vesselId);
            if (string.IsNullOrEmpty(text)) return false;

            SendVessel(client, vesselId, text);
            return true;
        }

        internal static void SendVessel(ClientStructure client, Guid vesselId, string text) =>
            MessageQueuer.SendToClient<VesselSrvMsg>(client, CreateProto(vesselId, Encoding.UTF8.GetBytes(text), "Refused docking"));

        private static VesselProtoMsgData CreateProto(Guid vesselId, byte[] data, string reason)
        {
            var proto = ServerContext.ServerMessageFactory.CreateNewMessageData<VesselProtoMsgData>();
            proto.VesselId = vesselId;
            proto.GameTime = 0;
            proto.ForceReload = true;
            proto.Data = data;
            proto.NumBytes = data.Length;
            proto.Reason = reason;
            proto.EconomyLaunchId = proto.EconomyLaunchToken = proto.EconomyParentVesselId = proto.EconomySplitOperationId = Guid.Empty;
            proto.EconomyEvaCrew = null;
            proto.EconomyCargo = null;
            proto.EconomyManifestIndices = Array.Empty<int>();
            proto.EconomySplitParentData = Array.Empty<byte>();
            return proto;
        }

        private static void HandleVesselCouple(ClientStructure client, VesselBaseMsgData message)
        {
            var msgData = (VesselCoupleMsgData)message;
            var docking = MissionWatcher.Docking(client, msgData);
            var ships = docking == null ? null : FirstMissionSystem.BeforeDocking(client, msgData);

            if(VesselOwnershipSystem.Enabled || AgencyEconomyStore.ToolingEnabled)
            {
                var removedName = TryGetVesselName(msgData.CoupledVesselId);
                var removedParts = VesselStoreSystem.CurrentVessels.TryGetValue(msgData.CoupledVesselId, out var weak) ? AgencyVesselMap.PartIds(weak) : new uint[0];
                if(!VesselOwnershipSystem.Couple(client,msgData,out var newlyApplied) || !newlyApplied) return;
                if (docking != null) MissionLogSystem.Add(docking);
                if (ships != null) FirstMissionSystem.Docked(ships, msgData.GameTime);
                CouplingSystem.Joined(msgData, removedParts, Encoding.UTF8.GetString(msgData.MergedVesselData));
                CraftCreationAndRemovalLog.LogRemoved(msgData.CoupledVesselId, removedName, client.PlayerName, "Coupled/Docked");
                MessageQueuer.RelayMessage<VesselSrvMsg>(client,msgData);
                var merged=ServerContext.ServerMessageFactory.CreateNewMessageData<VesselProtoMsgData>(); merged.VesselId=msgData.VesselId; merged.ForceReload=true;merged.Data=msgData.MergedVesselData;merged.NumBytes=merged.Data.Length;merged.Reason="Authoritative coupled vessel";MessageQueuer.RelayMessage<VesselSrvMsg>(client,merged);
                var removed=ServerContext.ServerMessageFactory.CreateNewMessageData<VesselRemoveMsgData>(); removed.VesselId=msgData.CoupledVesselId;removed.Reason="Coupled/Docked";removed.BoardedVesselId=Guid.Empty;MessageQueuer.SendToAllClients<VesselSrvMsg>(removed);
                return;
            }
            LunaLog.Debug($"Coupling message received! Dominant vessel: {msgData.VesselId}");
            if (docking != null) MissionLogSystem.Add(docking);
            if (ships != null) FirstMissionSystem.Docked(ships, msgData.GameTime);
            MessageQueuer.RelayMessage<VesselSrvMsg>(client, msgData);

            if (VesselContext.RemovedVessels.ContainsKey(msgData.CoupledVesselId)) return;

            CouplingSystem.Begin(client, msgData);
        }
    }
}
