using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpCommon.Message.Data.Report;
using LmpCommon.Message.Interface;
using System.Collections.Concurrent;

namespace LmpClient.Systems.Report
{
    public class ReportMessageHandler : SubSystem<ReportSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            switch (msg.Data)
            {
                case ReportRequestMsgData request:
                    System.Asked(request);
                    break;
                case ReportPartMsgData part:
                    System.PartReceived(part);
                    break;
                case ReportRefusedMsgData refused:
                    System.Refused(refused.Seconds);
                    break;
                case ReportStoredMsgData stored:
                    System.StoredOnServer(stored);
                    break;
            }
        }
    }
}
