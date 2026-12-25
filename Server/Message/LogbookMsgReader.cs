using LmpCommon.Message.Data.Logbook;
using LmpCommon.Message.Interface;
using Server.Client;
using Server.Message.Base;
using Server.System;

namespace Server.Message
{
    public class LogbookMsgReader : ReaderBase
    {
        public override void HandleMessage(ClientStructure client, IClientMessageBase message)
        {
            switch (message.Data)
            {
                case LogbookRequestMsgData _:
                    GoalSystem.SendTo(client);
                    MissionLogSystem.SendTo(client);
                    FirstMissionSystem.SendTo(client);
                    break;
                case LogbookGoalChangeMsgData change:
                    GoalSystem.Change(client, change);
                    break;
                case LogbookMissionTickMsgData tick:
                    FirstMissionSystem.Change(client, tick);
                    break;
            }
            message.Recycle();
        }
    }
}
