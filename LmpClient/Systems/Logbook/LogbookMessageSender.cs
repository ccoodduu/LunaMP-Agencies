using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Network;
using LmpCommon.Logbook;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Logbook;
using LmpCommon.Message.Interface;
using LmpCommon.Missions;
using System;

namespace LmpClient.Systems.Logbook
{
    public class LogbookMessageSender : SubSystem<LogbookSystem>, IMessageSender
    {
        public void SendMessage(IMessageData msg)
        {
            NetworkSender.QueueOutgoingMessage(MessageFactory.CreateNew<LogbookCliMsg>(msg));
        }

        public void SendRequest() => SendMessage(NetworkMain.CliMsgFactory.CreateNewMessageData<LogbookRequestMsgData>());

        public void SendChange(GoalAction action, Guid goal, string text = "")
        {
            var change = NetworkMain.CliMsgFactory.CreateNewMessageData<LogbookGoalChangeMsgData>();
            change.Action = action;
            change.GoalId = goal;
            change.Text = text;
            SendMessage(change);
        }

        public void SendTick(MissionId mission, int step, bool done)
        {
            var tick = NetworkMain.CliMsgFactory.CreateNewMessageData<LogbookMissionTickMsgData>();
            tick.Mission = (byte)mission;
            tick.Step = (byte)step;
            tick.Done = done;
            SendMessage(tick);
        }
    }
}
