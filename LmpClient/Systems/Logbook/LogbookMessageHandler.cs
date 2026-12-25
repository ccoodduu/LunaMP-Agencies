using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpCommon.Message.Data.Logbook;
using LmpCommon.Message.Interface;
using System.Collections.Concurrent;

namespace LmpClient.Systems.Logbook
{
    public class LogbookMessageHandler : SubSystem<LogbookSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            switch (msg.Data)
            {
                case LogbookGoalsMsgData goals:
                    System.GoalsReceived(goals);
                    break;
                case LogbookEntriesMsgData entries:
                    System.EntriesReceived(entries);
                    break;
                case LogbookMissionsMsgData missions:
                    System.Missions.Received(missions.Ticks);
                    break;
            }
        }
    }
}
