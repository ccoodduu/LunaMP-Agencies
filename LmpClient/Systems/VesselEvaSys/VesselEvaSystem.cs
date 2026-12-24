using LmpClient.Base;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.TimeSync;
using LmpClient.Systems.VesselPositionSys;
using LmpClient.VesselUtilities;
using LmpCommon.Eva;
using LmpCommon.Time;
using System;
using System.Collections.Generic;

namespace LmpClient.Systems.VesselEvaSys
{
    /// <summary>
    /// Sends how our own kerbals on EVA look and keeps what the other players send about theirs. <see cref="RemoteKerbal"/>
    /// shows it.
    /// </summary>
    public class VesselEvaSystem : MessageSystem<VesselEvaSystem, VesselEvaMessageSender, VesselEvaMessageHandler>
    {
        private readonly Dictionary<Guid, EvaPoseTracker> _own = new Dictionary<Guid, EvaPoseTracker>();
        private readonly Dictionary<Guid, EvaLook> _current = new Dictionary<Guid, EvaLook>();
        private readonly Dictionary<Guid, Queue<KeyValuePair<double, EvaLook>>> _upcoming =
            new Dictionary<Guid, Queue<KeyValuePair<double, EvaLook>>>();

        public override string SystemName { get; } = nameof(VesselEvaSystem);

        protected override void OnEnabled()
        {
            base.OnEnabled();
            SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, TakeDueLooks));
            SetupRoutine(new RoutineDefinition(0, RoutineExecution.LateUpdate, SendOwnKerbals));
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            _own.Clear();
            _current.Clear();
            _upcoming.Clear();
        }

        public void RemoveVessel(Guid vesselId)
        {
            _own.Remove(vesselId);
            _current.Remove(vesselId);
            _upcoming.Remove(vesselId);
        }

        public void Received(Guid vesselId, double gameTime, in EvaLook look)
        {
            if (!_upcoming.TryGetValue(vesselId, out var queue))
                _upcoming[vesselId] = queue = new Queue<KeyValuePair<double, EvaLook>>();
            //The clock of the owner was set back, or somebody else is the owner now. What waits for a later time would hold up everything after it
            if (queue.Count > 0 && queue.Peek().Key > gameTime) queue.Clear();
            queue.Enqueue(new KeyValuePair<double, EvaLook>(gameTime, look));
        }

        /// <summary>
        /// How the kerbal looks for its owner, or did so when the owner last sent it.
        /// </summary>
        public bool TryGetLook(Guid vesselId, out EvaLook look) => _current.TryGetValue(vesselId, out look);

        /// <summary>
        /// A look waits as long as the position that belongs to it, so a jump starts when the kerbal rises.
        /// </summary>
        private void TakeDueLooks()
        {
            foreach (var vessel in _upcoming)
            {
                if (!VesselPositionSystem.TryGetShownTime(vessel.Key, out var shownTime))
                    shownTime = TimeSyncSystem.UniversalTime - VesselCommon.PositionAndFlightStateMessageOffsetSec(0);
                while (vessel.Value.Count > 0 && vessel.Value.Peek().Key <= shownTime)
                    _current[vessel.Key] = vessel.Value.Dequeue().Value;
            }
        }

        private void SendOwnKerbals()
        {
            if (!HighLogic.LoadedSceneIsFlight || VesselCommon.IsSpectating) return;

            foreach (var vessel in FlightGlobals.VesselsLoaded)
            {
                if (!vessel || !vessel.isEVA || !LockSystem.LockQuery.UpdateLockBelongsToPlayer(vessel.id, SettingsSystem.CurrentSettings.PlayerName))
                    continue;

                var kerbal = vessel.evaController;
                if (!kerbal || !kerbal.Ready) continue;

                if (!_own.TryGetValue(vessel.id, out var tracker))
                    _own[vessel.id] = tracker = new EvaPoseTracker();

                var look = OwnKerbal.LookOf(kerbal, tracker);
                if (tracker.ShouldSend(look, LunaComputerTime.UtcNow, TimeSyncSystem.UniversalTime))
                    MessageSender.SendLook(vessel.id, look, tracker.GameTime);
            }
        }
    }
}
