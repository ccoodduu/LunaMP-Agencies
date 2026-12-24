using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Network;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Editor;
using LmpCommon.Message.Interface;
using System;

namespace LmpClient.Systems.SharedEditor
{
    public class SharedEditorMessageSender : SubSystem<SharedEditorSystem>, IMessageSender
    {
        public void SendMessage(IMessageData msg)
        {
            NetworkSender.QueueOutgoingMessage(MessageFactory.CreateNew<EditorCliMsg>(msg));
        }

        public void SendListRequest() => SendMessage(Create<EditorListMsgData>(Guid.Empty));

        public void SendJoin(Guid craftId) => SendMessage(Create<EditorJoinMsgData>(craftId));

        public void SendLeave(Guid craftId, bool launched)
        {
            var leave = Create<EditorLeaveMsgData>(craftId);
            leave.Launched = launched;
            SendMessage(leave);
        }

        public void SendOpen(Guid craftId, bool sph, byte[] craft)
        {
            var open = Create<EditorOpenMsgData>(craftId);
            open.Sph = sph;
            Fill(open, 0, craft, new string[0]);
            SendMessage(open);
        }

        public void SendCraft(Guid craftId, int number, byte[] craft, string[] inHand)
        {
            var change = Create<EditorCraftMsgData>(craftId);
            Fill(change, number, craft, inHand);
            SendMessage(change);
        }

        public void SendHand(Guid craftId, string[] inHand)
        {
            var hand = Create<EditorHandMsgData>(craftId);
            hand.InHand = inHand;
            SendMessage(hand);
        }

        private static void Fill(EditorCraftMsgData data, int number, byte[] craft, string[] inHand)
        {
            data.Number = number;
            data.InHand = inHand;
            data.Data = craft;
            data.NumBytes = craft.Length;
        }

        private static T Create<T>(Guid craftId) where T : EditorBaseMsgData
        {
            var data = NetworkMain.CliMsgFactory.CreateNewMessageData<T>();
            data.CraftId = craftId;
            data.PlayerName = SettingsSystem.CurrentSettings.PlayerName;
            return data;
        }
    }
}
