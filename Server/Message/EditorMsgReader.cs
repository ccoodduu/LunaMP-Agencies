using LmpCommon.Message.Data.Editor;
using LmpCommon.Message.Interface;
using Server.Client;
using Server.Message.Base;
using Server.System;

namespace Server.Message
{
    public class EditorMsgReader : ReaderBase
    {
        public override void HandleMessage(ClientStructure client, IClientMessageBase message)
        {
            switch (message.Data)
            {
                case EditorListMsgData _:
                    SharedEditorSystem.SendList(client);
                    break;
                case EditorOpenMsgData open:
                    SharedEditorSystem.Open(client, open);
                    break;
                case EditorJoinMsgData join:
                    SharedEditorSystem.Join(client, join.CraftId);
                    break;
                case EditorLeaveMsgData leave:
                    SharedEditorSystem.Leave(client, leave.Launched);
                    break;
                case EditorCraftMsgData craft:
                    SharedEditorSystem.Change(client, craft);
                    break;
                case EditorHandMsgData hand:
                    SharedEditorSystem.Hold(client, hand);
                    break;
            }
        }
    }
}
