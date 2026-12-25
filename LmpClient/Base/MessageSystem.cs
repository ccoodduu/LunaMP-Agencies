using LmpClient.Base.Interface;
using LmpClient.Network;
using LmpCommon;
using LmpCommon.Message.Interface;
using System;
using System.Collections.Concurrent;

namespace LmpClient.Base
{
    public abstract class MessageSystem<T, TS, TH> : System<T>
        where T : System<T>, new()
        where TS : class, IMessageSender, new()
        where TH : class, IMessageHandler, new()
    {
        /// <summary>
        /// You can set this property to false if your MessageHandler.HandleMessage doesn't call anything 
        /// from Unity and you have your collections as concurrent
        /// </summary>
        protected virtual bool ProcessMessagesInUnityThread => true;

        public TS MessageSender { get; } = new TS();
        public TH MessageHandler { get; } = new TH();

        /// <summary>
        /// Not in the unity thread, but still in their order: of two states of the same kerbal the last one counts
        /// </summary>
        private readonly InOrder<IServerMessageBase> _outsideOfUnity;

        protected MessageSystem()
        {
            _outsideOfUnity = new InOrder<IServerMessageBase>(HandleMessage, e => LunaLog.LogError($"[LMP]: A message for {SystemName} failed: {e}"));
        }

        public virtual void EnqueueMessage(IServerMessageBase msg)
        {
            if (ProcessMessagesInUnityThread)
            {
                MessageHandler.IncomingMessages.Enqueue(msg);
            }
            else
            {
                _outsideOfUnity.Add(msg);
            }
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();

            //Clear the message queue on disabling
            if (ProcessMessagesInUnityThread)
                MessageHandler.IncomingMessages = new ConcurrentQueue<IServerMessageBase>();
            else
                _outsideOfUnity.Clear();
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();

            //During the update we receive and handle all received messages. 
            //We won't process them until the system is turned ENABLED
            if (ProcessMessagesInUnityThread)
                SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, ReadAndHandleAllReceivedMessages));
        }

        /// <summary>
        /// Reads all the message queue and calls the handling sub-system
        /// </summary>
        protected void ReadAndHandleAllReceivedMessages()
        {
            if (!ProcessMessagesInUnityThread)
            {
                if (!_outsideOfUnity.WaitForAll(TimeSpan.FromSeconds(5))) LunaLog.LogWarning($"[LMP]: {SystemName} is late with its messages");
                return;
            }

            while (MessageHandler.IncomingMessages.TryDequeue(out var msg))
            {
                HandleMessage(msg);
            }
        }

        private void HandleMessage(IServerMessageBase msg)
        {
            try
            {
                MessageHandler.HandleMessage(msg);
            }
            catch (Exception e)
            {
                LunaLog.LogError($"Error handling message type {msg.Data.GetType()}. Details: {e}");
                NetworkConnection.Disconnect($"Error handling message type {msg.Data.GetType()}. Details: {e}");
            }
            finally
            {
                msg.Recycle();
            }
        }
    }
}
