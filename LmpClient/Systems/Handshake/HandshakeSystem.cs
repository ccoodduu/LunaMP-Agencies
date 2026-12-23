using LmpClient.Base;

namespace LmpClient.Systems.Handshake
{
    public class HandshakeSystem : MessageSystem<HandshakeSystem, HandshakeMessageSender, HandshakeMessageHandler>
    {
        public override string SystemName { get; } = nameof(HandshakeSystem);

        protected override bool AlwaysEnabled => true;
        protected override bool ProcessMessagesInUnityThread => false;

        /// <summary>Set by the network thread. KSP's parts are only read on the main thread.</summary>
        public volatile bool ModsRequested;

        public HandshakeSystem() => SetupRoutine(new RoutineDefinition(500, RoutineExecution.Update, SendRequestedMods));

        private void SendRequestedMods()
        {
            if (!ModsRequested) return;
            ModsRequested = false;
            MessageSender.SendMods();
        }
    }
}
