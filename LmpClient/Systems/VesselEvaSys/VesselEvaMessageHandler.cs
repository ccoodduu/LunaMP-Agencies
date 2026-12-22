using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.VesselUtilities;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using System.Collections.Concurrent;

namespace LmpClient.Systems.VesselEvaSys
{
    public class VesselEvaMessageHandler : SubSystem<VesselEvaSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (!(msg.Data is VesselEvaMsgData msgData)) return;

            if (VesselCommon.DoVesselChecks(msgData.VesselId))
                System.Received(msgData.VesselId, msgData.GameTime, msgData.Look);
        }
    }
}
