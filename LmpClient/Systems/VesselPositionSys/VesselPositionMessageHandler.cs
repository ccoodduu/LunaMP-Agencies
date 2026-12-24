using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.VesselUtilities;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using System.Collections.Concurrent;

namespace LmpClient.Systems.VesselPositionSys
{
    public class VesselPositionMessageHandler : SubSystem<VesselPositionSystem>, IMessageHandler
    {
        private readonly object _lock = new object();

        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (!(msg.Data is VesselPositionMsgData msgData)) return;

            //An orbit without a size, see VesselPositionMessageSender. Another version may still send it
            if (msgData.Orbit[2] == 0) return;

            var vesselId = msgData.VesselId;
            if (!VesselCommon.DoVesselChecks(vesselId))
                return;

            //Every message is a task of its own, so two of them can be here at the same time
            lock (_lock)
            {
                var clock = VesselPositionSystem.HearFromOwner(msgData, out var progress);

                //The vessel may be removed at any moment, so do not rely on having both of these or none
                var queue = VesselPositionSystem.TargetVesselUpdateQueue.GetOrAdd(vesselId, _ => new PositionUpdateQueue { Clock = clock });
                if (VesselPositionSystem.CurrentVesselUpdate.ContainsKey(vesselId))
                    queue.Enqueue(msgData, clock, progress);
                else
                    VesselPositionSystem.CurrentVesselUpdate.TryAdd(vesselId, new VesselPositionUpdate(msgData));
            }
        }
    }
}
