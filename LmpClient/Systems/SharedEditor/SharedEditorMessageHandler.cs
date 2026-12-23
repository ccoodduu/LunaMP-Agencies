using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpCommon.Craft;
using LmpCommon.Message.Data.Editor;
using LmpCommon.Message.Interface;
using System.Collections.Concurrent;

namespace LmpClient.Systems.SharedEditor
{
    public class SharedEditorMessageHandler : SubSystem<SharedEditorSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            switch (msg.Data)
            {
                case EditorListMsgData list:
                    System.ListArrived(list.Crafts);
                    break;
                case EditorCraftMsgData craft:
                    System.CraftArrived(craft.CraftId, craft.Number, craft.PlayerName, CraftText.Unpack(craft.Data, craft.NumBytes));
                    break;
                case EditorLeaveMsgData left:
                    System.BuilderLeft(left.CraftId, left.PlayerName, left.Launched, left.LostParts);
                    break;
            }
        }
    }
}
