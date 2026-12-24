using LmpCommon.Message.Data.Report;
using LmpCommon.Message.Interface;
using LmpCommon.Report;
using Server.Client;
using Server.Message.Base;
using Server.Reports;

namespace Server.Message
{
    public class ReportMsgReader : ReaderBase
    {
        public override void HandleMessage(ClientStructure client, IClientMessageBase message)
        {
            switch (message.Data)
            {
                case ReportBeginMsgData begin:
                    ReportSystem.Begin(client, ReportFile.OneLine(begin.Text));
                    break;
                case ReportPartMsgData part:
                    ReportSystem.PartReceived(client, part);
                    break;
                case ReportChatMsgData chat:
                    ReportSystem.SetChat(client, chat.LeaveOut);
                    break;
            }

            message.Recycle();
        }
    }
}
