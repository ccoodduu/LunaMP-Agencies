using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Extensions;
using LmpClient.Network;
using LmpClient.Systems.TimeSync;
using LmpClient.Systems.VesselRemoveSys;
using LmpClient.Utilities;
using LmpClient.VesselUtilities;
using LmpCommon;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using System;

namespace LmpClient.Systems.VesselProtoSys
{
    public class VesselProtoMessageSender : SubSystem<VesselProtoSystem>, IMessageSender
    {
        /// <summary>
        /// Pre allocated array to store the vessel data into it. Max 10 megabytes
        /// </summary>
        private static readonly byte[] VesselSerializedBytes = new byte[10 * 1024 * 1000];

        private static readonly object VesselArraySyncLock = new object();

        /// <summary>
        /// The last definition of a vessel has to be the last one that is sent
        /// </summary>
        private static readonly InOrder<Action> BeingPrepared = new InOrder<Action>(prepare => prepare(), e => LunaLog.LogError($"[LMP]: Could not send a vessel: {e}"));

        public void SendMessage(IMessageData msg)
        {
            NetworkSender.QueueOutgoingMessage(MessageFactory.CreateNew<VesselCliMsg>(msg));
        }

        /// <summary>
        /// Sends a vessel's proto/definition to the server.
        /// <paramref name="reason"/> is a human-readable description (e.g. "Flight ready (launch)", "Part decoupled")
        /// used by the server's craft create/remove audit log the first time a vessel is registered.
        /// </summary>
        public void SendVesselMessage(Vessel vessel, bool forceReload = false, string reason = null)
        {
            if (LmpClient.Systems.Agency.VesselPublicationGuard.Pending) return;
            if (vessel == null || vessel.state == Vessel.State.DEAD || VesselRemoveSystem.Singleton.VesselWillBeKilled(vessel.id))
                return;

            if (!vessel.orbitDriver)
            {
                LunaLog.LogWarning($"Cannot send vessel {vessel.vesselName} - {vessel.id}. It's orbit driver is null!");
                return;
            }

            if (vessel.orbitDriver.Ready())
            {
                vessel.protoVessel = vessel.BackupVessel();
                VesselProtoSystem.WasSent(vessel);
                SendVesselMessage(vessel.protoVessel, forceReload, reason);
            }
            else
            {
                var epoch = LmpClient.Systems.Agency.VesselPublicationGuard.CaptureEpoch();
                //Orbit driver is not ready so wait max 10 frames until it's ready
                CoroutineUtil.StartConditionRoutine("SendVesselMessage",
                    () => { if (LmpClient.Systems.Agency.VesselPublicationGuard.IsCurrent(epoch)) SendVesselMessage(vessel, forceReload, reason); },
                    () => vessel.orbitDriver.Ready(), 10);
            }
        }

        /// <summary>
        /// Queues the vessel before it returns, so what is sent next arrives after it. Costs a moment, unlike the other way.
        /// </summary>
        public void SendVesselAtOnce(Vessel vessel, string reason)
        {
            if (LmpClient.Systems.Agency.VesselPublicationGuard.Pending || !vessel || vessel.state == Vessel.State.DEAD || !vessel.orbitDriver || !vessel.orbitDriver.Ready() ||
                VesselRemoveSystem.Singleton.VesselWillBeKilled(vessel.id)) return;

            vessel.protoVessel = vessel.BackupVessel();
            VesselProtoSystem.WasSent(vessel);
            var cargo = LmpClient.Systems.Agency.ToolingClient.Enabled ? LmpClient.Systems.Agency.ToolingManifestBuilder.CaptureCargo(vessel.protoVessel) : null;
            //Older ones may still wait
            if (!BeingPrepared.WaitForAll(TimeSpan.FromSeconds(5))) LunaLog.LogWarning($"[LMP]: {vessel.vesselName} is sent before older versions of it");
            PrepareAndSendProtoVessel(vessel.protoVessel, false, reason, LmpClient.Systems.Agency.VesselPublicationGuard.CaptureEpoch(), cargo);
        }

        #region Private methods

        private void SendVesselMessage(ProtoVessel protoVessel, bool forceReload, string reason)
        {
            if (protoVessel == null || protoVessel.vesselID == Guid.Empty) return;
            //Doing this in another thread can crash the game as during the serialization into a config node Lingoona is called...
            //TODO: Check if this works fine with the new unity version as it used to crash....
            var epoch = LmpClient.Systems.Agency.VesselPublicationGuard.CaptureEpoch();
            var cargo = LmpClient.Systems.Agency.ToolingClient.Enabled ? LmpClient.Systems.Agency.ToolingManifestBuilder.CaptureCargo(protoVessel) : null;
            BeingPrepared.Add(() => PrepareAndSendProtoVessel(protoVessel, forceReload, reason, epoch, cargo));
        }

        /// <summary>
        /// This method prepares the protovessel class and send the message, it's intended to be run in another thread
        /// </summary>
        private void PrepareAndSendProtoVessel(ProtoVessel protoVessel, bool forceReload, string reason, long epoch, LmpCommon.Agency.ToolingCargo[] cargo)
        {
            if (!LmpClient.Systems.Agency.VesselPublicationGuard.IsCurrent(epoch)) return;
            //Never send empty vessel id's (it happens with flags...)
            if (protoVessel.vesselID == Guid.Empty) return;

            //VesselSerializedBytes is shared so lock it!
            lock (VesselArraySyncLock)
            {
                VesselSerializer.SerializeVesselToArray(protoVessel, VesselSerializedBytes, out var numBytes);
                if (numBytes > 0)
                {
                    var msgData = NetworkMain.CliMsgFactory.CreateNewMessageData<VesselProtoMsgData>();
                    msgData.GameTime = TimeSyncSystem.UniversalTime;
                    msgData.VesselId = protoVessel.vesselID;
                    msgData.NumBytes = numBytes;
                    msgData.ForceReload = forceReload;
                    msgData.Reason = reason;
                    msgData.EconomyCargo = cargo;
                    LmpClient.Systems.Agency.ToolingClient.FillLaunchTail(protoVessel, msgData);
                    LmpClient.Systems.Agency.TradeClient.FillLaunchTail(protoVessel.vesselID, msgData);
                    if (msgData.Data.Length < numBytes)
                        Array.Resize(ref msgData.Data, numBytes);
                    Array.Copy(VesselSerializedBytes, 0, msgData.Data, 0, numBytes);

                    NetworkSender.QueueOutgoingMessage(MessageFactory.CreateNew<VesselCliMsg>(msgData), epoch);
                }
                else
                {
                    if (protoVessel.vesselType == VesselType.Debris)
                    {
                        LunaLog.Log($"Serialization of debris vessel: {protoVessel.vesselID} name: {protoVessel.vesselName} failed. Adding to kill list");
                        VesselRemoveSystem.Singleton.KillVessel(protoVessel.vesselID, true, "Serialization of debris failed");
                    }
                }
            }
        }

        #endregion
    }
}
