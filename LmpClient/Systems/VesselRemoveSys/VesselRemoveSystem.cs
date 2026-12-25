using KSP.UI.Screens;
using LmpClient.Base;
using LmpClient.Events;
using LmpClient.Localization;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.Utilities;
using LmpClient.VesselUtilities;
using LmpCommon.Time;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using UniLinq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LmpClient.Systems.VesselRemoveSys
{
    /// <summary>
    /// This system handles the killing of vessels. We kill the vessels that are not in our subspace and 
    /// the vessels that are destroyed, old copies of changed vessels or when they dock
    /// </summary>
    public class VesselRemoveSystem : MessageSystem<VesselRemoveSystem, VesselRemoveMessageSender, VesselRemoveMessageHandler>
    {
        #region Fields & properties

        private const int MaxTimeToKeepVesselsInRemoveListMs = 2500;

        /// <summary>
        /// How long the vessel with a kerbal that boarded it may take to arrive after the news that the kerbal is no longer outside
        /// </summary>
        private const float WaitForBoardedVessel = 2f;

        /// <summary>
        /// The kerbals outside who boarded a vessel that is not here yet with its new crew
        /// </summary>
        private readonly Dictionary<Guid, KeyValuePair<Guid, float>> _boarding = new Dictionary<Guid, KeyValuePair<Guid, float>>();

        /// <summary>
        /// The next scene begins with the vessels of the saved game, which can be older than their removal
        /// </summary>
        private readonly HashSet<Guid> _removedWhileLoading = new HashSet<Guid>();
        private bool _isLoadingScene;

        private VesselRemoveEvents VesselRemoveEvents { get; } = new VesselRemoveEvents();
        public ConcurrentDictionary<Guid, DateTime> RemovedVessels { get; } = new ConcurrentDictionary<Guid, DateTime>();

        #endregion

        #region Base overrides

        public override string SystemName { get; } = nameof(VesselRemoveSystem);

        protected override void OnEnabled()
        {
            base.OnEnabled();
            GameEvents.OnVesselRecoveryRequested.Add(VesselRemoveEvents.OnVesselRecovering);
            GameEvents.onVesselRecovered.Add(VesselRemoveEvents.OnVesselRecovered);
            GameEvents.onVesselTerminated.Add(VesselRemoveEvents.OnVesselTerminated);
            GameEvents.onVesselWillDestroy.Add(VesselRemoveEvents.OnVesselWillDestroy);
            GameEvents.onGameSceneLoadRequested.Add(SceneLoadBegins);
            GameEvents.onLevelWasLoadedGUIReady.Add(SceneHasLoaded);

            SetupRoutine(new RoutineDefinition(2500, RoutineExecution.Update, FlushRemovedVessels));
            SetupRoutine(new RoutineDefinition(500, RoutineExecution.Update, RemoveLateBoarders));
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            ClearSystem();
            GameEvents.OnVesselRecoveryRequested.Remove(VesselRemoveEvents.OnVesselRecovering);
            GameEvents.onVesselRecovered.Remove(VesselRemoveEvents.OnVesselRecovered);
            GameEvents.onVesselTerminated.Remove(VesselRemoveEvents.OnVesselTerminated);
            GameEvents.onVesselWillDestroy.Remove(VesselRemoveEvents.OnVesselWillDestroy);
            GameEvents.onGameSceneLoadRequested.Remove(SceneLoadBegins);
            GameEvents.onLevelWasLoadedGUIReady.Remove(SceneHasLoaded);
        }

        #endregion

        #region Public

        /// <summary>
        /// Every system has its own message queue. Call this before the definition of a vessel is applied: a removal that was sent earlier,
        /// for example of a kerbal that boarded this vessel, has to come first.
        /// </summary>
        public void HandleReceivedRemovals() => ReadAndHandleAllReceivedMessages();

        /// <summary>
        /// Clears the dictionary, you should call this method when switching scene
        /// </summary>
        public void ClearSystem()
        {
            RemovedVessels.Clear();
            _boarding.Clear();
            _removedWhileLoading.Clear();
            _isLoadingScene = false;
        }

        /// <summary>
        /// Whether it is this game that destroys a vessel and says so. When nobody has the locks of the vessel, as while all players are in the space
        /// center, every game does what KSP does. But somebody may have them of whom this game has not heard yet: when the vessel has just come,
        /// or when another player has a kerbal in it
        /// </summary>
        public static bool DecidesAbout(Vessel vessel)
        {
            var locks = LockSystem.LockQuery;
            var me = SettingsSystem.CurrentSettings.PlayerName;
            if (locks.UpdateLockExists(vessel.id) || locks.UnloadedUpdateLockExists(vessel.id))
                return locks.UpdateLockBelongsToPlayer(vessel.id, me) || locks.UnloadedUpdateLockBelongsToPlayer(vessel.id, me);

            if (VesselProtoSystem.Singleton.HasJustArrived(vessel.id)) return false;

            foreach (var kerbal in vessel.GetVesselCrew())
                if (locks.KerbalLockExists(kerbal.name) && !locks.KerbalLockBelongsToPlayer(kerbal.name, me)) return false;

            return true;
        }

        /// <summary>
        /// A kerbal climbed into a vessel. Keeps it outside until the vessel arrives with it, so it is never in none of the two. False when
        /// nobody can see that here
        /// </summary>
        public bool KerbalBoards(Guid kerbalVesselId, Guid boardedVesselId)
        {
            bool IsHere(Guid id) => FlightGlobals.FindVessel(id) is Vessel vessel && vessel != null && vessel.loaded;
            if (boardedVesselId == Guid.Empty || !HighLogic.LoadedSceneIsFlight || !IsHere(kerbalVesselId) || !IsHere(boardedVesselId)) return false;

            RemovedVessels.TryAdd(kerbalVesselId, LunaNetworkTime.UtcNow);
            _boarding[kerbalVesselId] = new KeyValuePair<Guid, float>(boardedVesselId, Time.realtimeSinceStartup + WaitForBoardedVessel);
            return true;
        }

        /// <summary>
        /// The vessel is a kerbal who is gone in a moment
        /// </summary>
        public bool IsBoarding(Guid vesselId) => _boarding.ContainsKey(vesselId);

        /// <summary>
        /// Call it before a vessel is loaded: the kerbals in it who boarded it are no longer outside
        /// </summary>
        public void KerbalsAreAboard(ProtoVessel vessel)
        {
            if (_boarding.Count == 0) return;

            var crew = new HashSet<string>(vessel.protoPartSnapshots.SelectMany(p => p.protoCrewNames));
            FinishBoarding((kerbalVessel, wait) => wait.Key == vessel.vesselID &&
                                                  FlightGlobals.FindVessel(kerbalVessel)?.GetVesselCrew().Any(k => crew.Contains(k.name)) == true);
        }

        private void RemoveLateBoarders()
        {
            if (_boarding.Count > 0) FinishBoarding((_, wait) => Time.realtimeSinceStartup > wait.Value);
        }

        private void FinishBoarding(Func<Guid, KeyValuePair<Guid, float>, bool> isOver)
        {
            foreach (var kerbalVessel in _boarding.Where(b => isOver(b.Key, b.Value)).Select(b => b.Key).ToList())
            {
                _boarding.Remove(kerbalVessel);
                KillVessel(kerbalVessel, true, "The kerbal boarded a vessel");
            }
        }

        /// <summary>
        /// Check if vessel is in the kill list
        /// </summary>
        public bool VesselWillBeKilled(Guid vesselId)
        {
            return RemovedVessels.ContainsKey(vesselId);
        }

        /// <summary>
        /// Kills a vessel.
        /// </summary>
        public void DelayedKillVessel(Guid vesselId, bool addToKilledList, string reason, int delayInMs)
        {
            CoroutineUtil.StartDelayedRoutine("DelayedKillVessel", () =>
            {
                LunaLog.Log($"Delayed attempt to kill vessel {vesselId}");
                KillVessel(vesselId, addToKilledList, reason);
            }, (float)TimeSpan.FromMilliseconds(delayInMs).TotalSeconds);
        }

        /// <summary>
        /// Kills a vessel.
        /// </summary>
        public void KillVessel(Guid vesselId, bool addToKilledList, string reason)
        {
            VesselCommon.RemoveVesselFromSystems(vesselId);
            VesselRemoveEvent.onLmpVesselRemoved.Fire(vesselId);

            if (addToKilledList)
            {
                //Always add to the killed list even if it exists that vessel or not.
                RemovedVessels.TryAdd(vesselId, LunaNetworkTime.UtcNow);
            }

            if (_isLoadingScene) _removedWhileLoading.Add(vesselId);

            var vessel = FlightGlobals.FindVessel(vesselId);
            //The editor has no vessels at first, only the saved game from which the next flight loads them
            if (!vessel) HighLogic.CurrentGame?.flightState?.protoVessels?.RemoveAll(v => v != null && v.vesselID == vesselId);
            KillVessel(vessel, reason);
        }

        /// <summary>
        /// Call it when a definition of the vessel arrived after its removal
        /// </summary>
        public void IsHereAgain(Guid vesselId) => _removedWhileLoading.Remove(vesselId);

        private void SceneLoadBegins(GameScenes next) => _isLoadingScene = true;

        private void SceneHasLoaded(GameScenes scene)
        {
            _isLoadingScene = false;
            var removed = _removedWhileLoading.ToList();
            _removedWhileLoading.Clear();
            foreach (var vesselId in removed)
            {
                var vessel = FlightGlobals.FindVessel(vesselId);
                //As for a removal in flight: nobody loses the vessel that they are flying
                if (vessel && vessel == FlightGlobals.ActiveVessel && !VesselCommon.IsSpectating) continue;

                HighLogic.CurrentGame?.flightState?.protoVessels?.RemoveAll(v => v != null && v.vesselID == vesselId);
                KillVessel(vessel, "It was removed while the scene was loading");
            }
        }

        /// <summary>
        /// The space center loads the saved game. Without saving first, the vessels of that older save come back,
        /// also those that were docked to another vessel or removed since then
        /// </summary>
        public static void LeaveFlight()
        {
            try
            {
                GamePersistence.SaveGame(HighLogic.CurrentGame.Updated(), "persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Error saving the game before leaving the flight: {e}");
            }

            HighLogic.LoadScene(GameScenes.SPACECENTER);
        }

        /// <summary>
        /// Kills a vessel.
        /// </summary>
        private static void KillVessel(Vessel killVessel, string reason)
        {
            if (killVessel == null || killVessel.state == Vessel.State.DEAD)
                return;

            LunaLog.Log($"[LMP]: Killing vessel {killVessel.id}. Reason: {reason}");
            var mustLeaveFlight = !SwitchVesselIfKillingActiveVessel(killVessel);

            try
            {
                if (FlightGlobals.fetch?.VesselTarget?.GetVessel()?.id == killVessel.id)
                {
                    FlightGlobals.fetch.SetVesselTarget(null);
                }

                FlightGlobals.RemoveVessel(killVessel);
                // Disable the GameObject immediately so Unity stops invoking FixedUpdate on the
                // vessel MonoBehaviour. Without this, Vessel.FixedUpdate → Vessel.UpdateCaches()
                // runs between here and when Object.Destroy is actually processed (end-of-frame),
                // finding parts whose GameObjects are already marked destroyed → NullReferenceException.
                killVessel.gameObject.SetActive(false);
                if (killVessel.parts != null)
                {
                    foreach (var part in killVessel.parts)
                    {
                        if (part != null) Object.Destroy(part.gameObject);
                    }
                }
                Object.Destroy(killVessel.gameObject);

                HighLogic.CurrentGame?.flightState?.protoVessels?.RemoveAll(v => v == null || v.vesselID == killVessel.id);
                if (KSCVesselMarkers.fetch) KSCVesselMarkers.fetch.RefreshMarkers();
            }
            catch (Exception killException)
            {
                LunaLog.LogError($"[LMP]: Error destroying vessel: {killException}");
            }

            if (mustLeaveFlight) LeaveFlight();
        }

        #endregion

        #region Update methods

        /// <summary>
        /// Flush vessels older than <see cref="MaxTimeToKeepVesselsInRemoveListMs"/> seconds
        /// </summary>
        private void FlushRemovedVessels()
        {
            var vesselsToFlush = RemovedVessels
                .Where(v => (LunaNetworkTime.UtcNow - v.Value) > TimeSpan.FromMilliseconds(MaxTimeToKeepVesselsInRemoveListMs))
                .Select(v => v.Key);

            foreach (var vesselId in vesselsToFlush)
            {
                RemovedVessels.TryRemove(vesselId, out _);
            }
        }

        #endregion

        #region Private methods

        /// <summary>
        /// Returns false when the active vessel dies and there is no other vessel to switch to
        /// </summary>
        private static bool SwitchVesselIfKillingActiveVessel(Vessel killVessel)
        {
            if (!FlightGlobals.ActiveVessel || FlightGlobals.ActiveVessel.id != killVessel.id) return true;

            if (FlightGlobals.fetch != null) FlightGlobals.fetch.SetVesselTarget(null);
            LunaScreenMsg.PostScreenMessage(LocalizationContainer.ScreenText.SpectatingRemoved, 10f, ScreenMessageStyle.UPPER_CENTER);

            //Try to switch to a nearby loaded vessel...
            var otherVessel = FlightGlobals.FindNearestControllableVessel(killVessel);
            if (otherVessel == null) return false;

            FlightGlobals.ForceSetActiveVessel(otherVessel);
            return true;
        }

        #endregion
    }
}
