using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Systems.VesselCoupleSys;
using LmpClient.VesselUtilities;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using System.Collections.Concurrent;

namespace LmpClient.Systems.VesselRemoveSys
{
    public class VesselRemoveMessageHandler : SubSystem<VesselRemoveSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (!(msg.Data is VesselRemoveMsgData msgData)) return;
            VesselCoupleSystem.Singleton.HandleReceivedCouplings();

            if (!VesselCommon.IsSpectating && FlightGlobals.ActiveVessel && FlightGlobals.ActiveVessel.id == msgData.VesselId)
                return;

            //Otherwise a part that broke off and is gone already would appear later, and stay
            VesselCommon.CatchUpWith(msgData.VesselId);
            System.KillVessel(msgData.VesselId, msgData.AddToKillList, "Received a vessel remove message from server");
        }
    }
}
