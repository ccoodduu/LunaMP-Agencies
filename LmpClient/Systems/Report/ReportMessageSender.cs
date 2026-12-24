using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Network;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Report;
using LmpCommon.Message.Interface;
using LmpCommon.Report;

namespace LmpClient.Systems.Report
{
    public class ReportMessageSender : SubSystem<ReportSystem>, IMessageSender
    {
        public void SendMessage(IMessageData msg)
        {
            NetworkSender.QueueOutgoingMessage(MessageFactory.CreateNew<ReportCliMsg>(msg));
        }

        public void SendBegin(string text)
        {
            var begin = NetworkMain.CliMsgFactory.CreateNewMessageData<ReportBeginMsgData>();
            begin.Text = text;
            SendMessage(begin);
        }

        public void SendChat(bool leaveOut)
        {
            var chat = NetworkMain.CliMsgFactory.CreateNewMessageData<ReportChatMsgData>();
            chat.LeaveOut = leaveOut;
            SendMessage(chat);
        }

        public void SendPiece(int report, int number, int count, byte[] piece) => SendPart(report, ReportPartState.Coming, number, count, piece);

        /// <summary>
        /// No part will come from here
        /// </summary>
        public void SendEnd(int report, ReportPartState why) => SendPart(report, why, 0, 0, new byte[0]);

        private void SendPart(int report, ReportPartState state, int number, int count, byte[] piece)
        {
            var part = NetworkMain.CliMsgFactory.CreateNewMessageData<ReportPartMsgData>();
            part.ReportId = report;
            part.Owner = string.Empty;
            part.State = state;
            part.Number = number;
            part.Count = count;
            part.Piece = piece;
            SendMessage(part);
        }
    }
}
