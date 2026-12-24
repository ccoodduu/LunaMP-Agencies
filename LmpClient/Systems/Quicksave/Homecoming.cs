using LmpClient.Localization;
using LmpClient.Network;
using LmpClient.Systems.Aboard;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.Systems.Warp;
using LmpCommon.Enums;
using LmpCommon.Quicksave;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.Quicksave
{
    /// <summary>
    /// The way of this game back into an earlier universe: to the main menu, onto the server when that is there again, and to
    /// the vessel or scene where the player was. The clock stands still meanwhile.
    /// </summary>
    public class Homecoming
    {
        private enum Step { None, Leaving, Connecting, Joining, Travelling }

        private const float SecondsForAll = 300;
        private const float SecondsToSayGoodbye = 20;
        private const float SecondsBetweenTries = 3;
        private const float SecondsForThePlace = 15;
        private const float SecondsForTheVessel = 20;
        private const float SecondsForTheScene = 120;
        /// <summary>KSP needs some frames to set up a scene, and changing it during these breaks its camera.</summary>
        private const float SecondsToSettle = 2;

        private Step _step;
        private float _beganAt;
        private float _stepAt;
        private float _triedAt;
        private bool _left;
        private PlayerPlace _place;
        private volatile bool _farewell;

        public bool UnderWay => _step != Step.None;

        public string Status
        {
            get
            {
                switch (_step)
                {
                    case Step.Leaving: return LocalizationContainer.GoBackText.Leaving;
                    case Step.Connecting: return LocalizationContainer.GoBackText.Connecting;
                    case Step.Joining: return LocalizationContainer.GoBackText.Joining;
                    default: return LocalizationContainer.GoBackText.Returning;
                }
            }
        }

        private float InStep => Time.realtimeSinceStartup - _stepAt;

        /// <summary>Called on the network thread. The announcement can get lost, but the connection always ends with this.</summary>
        public void Disconnected(string reason)
        {
            if (reason != null && reason.StartsWith(GoBackInfo.Farewell)) _farewell = true;
        }

        public void Begin()
        {
            // Who has almost arrived must leave once more when the server goes back again.
            if (_step != Step.None && _step != Step.Travelling) return;
            _beganAt = Time.realtimeSinceStartup;
            _place = null;
            GoTo(Step.Leaving);
            SaveUnfinishedCraft();
        }

        /// <summary>The server could not go back after all.</summary>
        public void StayedHere()
        {
            if (_step == Step.Leaving) _step = Step.None;
        }

        public void GiveUp()
        {
            LunaLog.Log($"[LMP]: Gave up coming back at step {_step}");
            _step = Step.None;
            // The others must not wait for somebody who does not come.
            if (MainSystem.NetworkState >= ClientState.Running) WarpSystem.Singleton.SharedWarp.Back();
        }

        public void ReturnTo(PlayerPlace place)
        {
            // Also for a player who joined by hand, for example after the game had crashed
            if (_step == Step.None) _beganAt = Time.realtimeSinceStartup;
            _place = place;
            LunaLog.Log($"[LMP]: Returning to {place}");
            GoTo(Step.Travelling);
        }

        public void Continue()
        {
            if (_farewell)
            {
                _farewell = false;
                Begin();
            }

            if (_step == Step.None) return;
            if (Time.realtimeSinceStartup - _beganAt > SecondsForAll)
            {
                QuicksaveSystem.Show(LocalizationContainer.GoBackText.NotJoined, 10);
                GiveUp();
                return;
            }

            var disconnected = MainSystem.NetworkState <= ClientState.Disconnected;
            switch (_step)
            {
                case Step.Leaving:
                    if (disconnected) Leave();
                    else if (InStep > SecondsToSayGoodbye) NetworkConnection.Disconnect(GoBackInfo.Farewell);
                    break;
                case Step.Connecting:
                    if (MainSystem.NetworkState >= ClientState.Connected) GoTo(Step.Joining);
                    else if (disconnected && Time.realtimeSinceStartup - _triedAt > SecondsBetweenTries)
                    {
                        _triedAt = Time.realtimeSinceStartup;
                        NetworkConnection.ConnectAgain();
                    }
                    break;
                case Step.Joining:
                    if (disconnected) GoTo(Step.Leaving);
                    else if (MainSystem.NetworkState < ClientState.Running) _stepAt = Time.realtimeSinceStartup;
                    else if (InStep > SecondsForThePlace) GiveUp(); // the server did not go back
                    break;
                case Step.Travelling:
                    if (disconnected) GiveUp();
                    else if (Travel()) Arrive();
                    break;
            }
        }

        private void GoTo(Step step)
        {
            _step = step;
            _stepAt = Time.realtimeSinceStartup;
            _left = false;
        }

        private void Leave()
        {
            if (HighLogic.LoadedScene != GameScenes.MAINMENU)
            {
                if (!_left) MainSystem.Singleton.ForceQuit = true;
                _left = true;
            }
            else if (Time.timeSinceLevelLoad > SecondsToSettle)
            {
                GoTo(Step.Connecting);
            }
        }

        /// <summary>Returns whether the player is there.</summary>
        private bool Travel()
        {
            if (!HighLogic.LoadedSceneIsGame || Time.timeSinceLevelLoad < SecondsToSettle) return false;
            switch (_place.Scene)
            {
                case PlaceScene.TrackingStation when HighLogic.LoadedScene == GameScenes.SPACECENTER:
                    SaveGame();
                    HighLogic.LoadScene(GameScenes.TRACKSTATION);
                    return false;
                case PlaceScene.Flight when HighLogic.LoadedScene == GameScenes.SPACECENTER:
                    return FlyVessel();
                case PlaceScene.Flight when HighLogic.LoadedSceneIsFlight && (!FlightGlobals.ready || !FlightGlobals.ActiveVessel):
                    return InStep > SecondsForTheScene;
                default:
                    return true;
            }
        }

        /// <summary>The vessels arrive one by one after the space center has loaded.</summary>
        private bool FlyVessel()
        {
            var vessel = FlightGlobals.Vessels.FirstOrDefault(v => v && v.id == _place.VesselId);
            var complete = VesselProtoSystem.Singleton.VesselProtos.All(q => q.Value.IsEmpty);
            if ((!vessel || !complete) && InStep < SecondsForTheVessel) return false;
            if (!vessel)
            {
                QuicksaveSystem.Show(LocalizationContainer.GoBackText.NoVessel, 10);
                return true;
            }

            AboardSystem.Singleton.KerbalToBeAgain = _place.Kerbal;
            SaveGame();
            FlightDriver.StartAndFocusVessel("persistent", FlightGlobals.Vessels.IndexOf(vessel));
            GoTo(Step.Travelling);
            return false;
        }

        private static void SaveGame() => GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);

        private void Arrive()
        {
            // A passenger may have been faster and has the controls.
            if (_place.Flies && HighLogic.LoadedSceneIsFlight && FlightGlobals.ActiveVessel && FlightGlobals.ActiveVessel.id == _place.VesselId &&
                !LockSystem.LockQuery.ControlLockBelongsToPlayer(_place.VesselId, SettingsSystem.CurrentSettings.PlayerName))
                LockSystem.Singleton.AcquireControlLock(_place.VesselId, true);

            LunaLog.Log($"[LMP]: Back in {HighLogic.LoadedScene}");
            _step = Step.None;
            WarpSystem.Singleton.SharedWarp.Back();
        }

        private static void SaveUnfinishedCraft()
        {
            if (!HighLogic.LoadedSceneIsEditor || !EditorLogic.fetch || EditorLogic.fetch.ship == null || EditorLogic.fetch.ship.parts.Count == 0) return;
            EditorLogic.fetch.ship.SaveShip().Save(ShipConstruction.GetSavePath(EditorLogic.autoShipName));
            QuicksaveSystem.Show(string.Format(LocalizationContainer.GoBackText.CraftSaved, EditorLogic.autoShipName), 10);
        }
    }
}
