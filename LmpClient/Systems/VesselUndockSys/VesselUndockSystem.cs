using LmpClient.Base;
using LmpClient.Events;
using LmpClient.Systems.VesselPositionSys;
using System;
using System.Collections.Concurrent;

namespace LmpClient.Systems.VesselUndockSys
{
    /// <summary>
    /// This class syncs the undocks between players
    /// </summary>
    public class VesselUndockSystem : MessageSystem<VesselUndockSystem, VesselUndockMessageSender, VesselUndockMessageHandler>
    {
        #region Fields & properties

        public ConcurrentDictionary<Guid, VesselUndockQueue> VesselUndocks { get; } = new ConcurrentDictionary<Guid, VesselUndockQueue>();
        private VesselUndockEvents VesselUndockEvents { get; } = new VesselUndockEvents();
        public bool IgnoreEvents { get; set; }
        public Guid ManuallyUndockingVesselId { get; set; }

        #endregion

        #region Base overrides        

        /// <summary>
        /// In another thread the message could be handled after the new vessel, which follows it and belongs to another system
        /// </summary>
        protected override bool ProcessMessagesInUnityThread => true;

        public override string SystemName { get; } = nameof(VesselUndockSystem);

        protected override void OnEnabled()
        {
            base.OnEnabled();
            PartEvent.onPartUndocking.Add(VesselUndockEvents.UndockStart);
            PartEvent.onPartUndocked.Add(VesselUndockEvents.UndockComplete);

            SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, ProcessVesselUndocks));
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            PartEvent.onPartUndocking.Remove(VesselUndockEvents.UndockStart);
            PartEvent.onPartUndocked.Remove(VesselUndockEvents.UndockComplete);

            VesselUndocks.Clear();
        }

        #endregion

        #region Update routines

        private void ProcessVesselUndocks()
        {
            foreach (var keyVal in VesselUndocks)
            {
                while (keyVal.Value.TryPeek(out var update) && VesselPositionSystem.IsDue(keyVal.Key, update.GameTime))
                {
                    keyVal.Value.TryDequeue(out update);
                    update.ProcessUndock();
                    keyVal.Value.Recycle(update);
                }
            }
        }

        #endregion

        #region Public methods

        /// <summary>
        /// The new vessel follows its undocking, but every system has its own message queue. Call this method before loading a new vessel
        /// </summary>
        public void HandleReceivedUndocks()
        {
            ReadReceivedUndocks();
            ProcessVesselUndocks();
        }

        public void ReadReceivedUndocks() => ReadAndHandleAllReceivedMessages();

        /// <summary>
        /// Removes a vessel from the system
        /// </summary>
        public void RemoveVessel(Guid vesselId)
        {
            VesselUndocks.TryRemove(vesselId, out _);
        }

        #endregion
    }
}
