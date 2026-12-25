using LmpClient.Base;
using LmpClient.Events;
using LmpClient.Systems.VesselPositionSys;
using System;
using System.Collections.Concurrent;

namespace LmpClient.Systems.VesselDecoupleSys
{
    /// <summary>
    /// This class syncs the decouples between players
    /// </summary>
    public class VesselDecoupleSystem : MessageSystem<VesselDecoupleSystem, VesselDecoupleMessageSender, VesselDecoupleMessageHandler>
    {
        #region Fields & properties

        public ConcurrentDictionary<Guid, VesselDecoupleQueue> VesselDecouples { get; } = new ConcurrentDictionary<Guid, VesselDecoupleQueue>();
        private VesselDecoupleEvents VesselDecoupleEvents { get; } = new VesselDecoupleEvents();
        public bool IgnoreEvents { get; set; }
        public Guid ManuallyDecouplingVesselId { get; set; }

        #endregion

        #region Base overrides        

        /// <summary>
        /// In another thread the message could be handled after the new vessel, which follows it and belongs to another system
        /// </summary>
        protected override bool ProcessMessagesInUnityThread => true;

        public override string SystemName { get; } = nameof(VesselDecoupleSystem);

        protected override void OnEnabled()
        {
            base.OnEnabled();
            PartEvent.onPartDecoupling.Add(VesselDecoupleEvents.DecoupleStart);
            PartEvent.onPartDecoupled.Add(VesselDecoupleEvents.DecoupleComplete);

            SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, ProcessVesselDecouples));
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            PartEvent.onPartDecoupling.Remove(VesselDecoupleEvents.DecoupleStart);
            PartEvent.onPartDecoupled.Remove(VesselDecoupleEvents.DecoupleComplete);

            VesselDecouples.Clear();
        }

        #endregion

        #region Update routines

        private void ProcessVesselDecouples()
        {
            foreach (var keyVal in VesselDecouples)
            {
                while (keyVal.Value.TryPeek(out var update) && VesselPositionSystem.IsDue(keyVal.Key, update.GameTime))
                {
                    keyVal.Value.TryDequeue(out update);
                    update.ProcessDecouple();
                    keyVal.Value.Recycle(update);
                }
            }
        }

        #endregion

        #region Public methods

        /// <summary>
        /// The new vessel follows its decoupling, but every system has its own message queue. Call this method before loading a new vessel
        /// </summary>
        public void HandleReceivedDecouples()
        {
            ReadReceivedDecouples();
            ProcessVesselDecouples();
        }

        public void ReadReceivedDecouples() => ReadAndHandleAllReceivedMessages();

        /// <summary>
        /// Removes a vessel from the system
        /// </summary>
        public void RemoveVessel(Guid vesselId)
        {
            VesselDecouples.TryRemove(vesselId, out _);
        }

        #endregion
    }
}
