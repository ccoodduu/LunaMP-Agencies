using LmpClient.Base;
using LmpClient.Systems.Aboard;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.TimeSync;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.VesselUtilities;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Quicksave;
using LmpCommon.Quicksave;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.Quicksave
{
    /// <summary>
    /// KSP's keys for quicksave and quickload, for everybody together. The server saves and goes back, see
    /// docs/design/restore-points.md. This system is never off, because it has to join the server again.
    /// </summary>
    public class QuicksaveSystem : MessageSystem<QuicksaveSystem, QuicksaveMessageSender, QuicksaveMessageHandler>
    {
        private const float HoldSeconds = 1;
        /// <summary>The clock can stand still, or this game can be in another time in the other warp modes. The server does not wait for long.</summary>
        private const float MaxSecondsToCapture = 1;

        private float? _pressedAt;
        private bool _ready;
        private int? _captureId;
        private double _captureTime;
        private float _captureAskedAt;

        public override string SystemName { get; } = nameof(QuicksaveSystem);

        protected override bool AlwaysEnabled => true;

        /// <summary>The latest state from the server, or null before the first</summary>
        public GoBackInfo State { get; private set; }

        public Homecoming Homecoming { get; } = new Homecoming();

        private static string Me => SettingsSystem.CurrentSettings.PlayerName;

        public QuicksaveSystem()
        {
            SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, ReadAndHandleAllReceivedMessages));
            SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, CaptureInTime));
            SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, CheckKeys));
            SetupRoutine(new RoutineDefinition(250, RoutineExecution.Update, CheckConnection));
        }

        public void Save() => MessageSender.SendRequest(QuicksaveAction.Save);

        public void Propose() => MessageSender.SendRequest(QuicksaveAction.Propose);

        public void Accept() => MessageSender.SendRequest(QuicksaveAction.Accept, State.Id);

        public void Decline() => MessageSender.SendRequest(QuicksaveAction.Decline, State.Id);

        private void CheckConnection()
        {
            if (MainSystem.NetworkState >= ClientState.Running)
            {
                if (!_ready) MessageSender.SendRequest(QuicksaveAction.Ready);
                _ready = true;
            }
            else
            {
                _ready = false;
                if (MainSystem.NetworkState <= ClientState.Disconnected) State = null;
            }

            Homecoming.Continue();
        }

        private void CheckKeys()
        {
            if (MainSystem.NetworkState < ClientState.Running || HighLogic.LoadedSceneIsEditor || !HighLogic.LoadedSceneIsGame || Homecoming.UnderWay)
            {
                _pressedAt = null;
                return;
            }

            if (GameSettings.QUICKSAVE.GetKeyDown()) Save();
            if (GameSettings.QUICKLOAD.GetKeyDown())
            {
                _pressedAt = Time.realtimeSinceStartup;
                Show($"Hold {GameSettings.QUICKLOAD.name} to go back to the last quicksave", HoldSeconds);
            }

            if (!GameSettings.QUICKLOAD.GetKey()) _pressedAt = null;
            if (Time.realtimeSinceStartup - _pressedAt < HoldSeconds || _pressedAt == null) return;
            _pressedAt = null;
            Propose();
        }

        /// <summary>The server is about to save, and only the games know exactly where everything is. All take their vessels at the same time.</summary>
        public void CaptureAt(int id, double time)
        {
            _captureId = id;
            _captureTime = time;
            _captureAskedAt = Time.realtimeSinceStartup;
        }

        private void CaptureInTime()
        {
            if (_captureId == null) return;
            var ahead = _captureTime - TimeSyncSystem.UniversalTime;
            if (ahead > 0 && ahead < MaxSecondsToCapture && Time.realtimeSinceStartup - _captureAskedAt < MaxSecondsToCapture) return;
            Capture(_captureId.Value);
            _captureId = null;
        }

        private void Capture(int id)
        {
            var place = CurrentPlace();
            if (place.Scene == PlaceScene.Flight && !VesselCommon.IsSpectating)
                foreach (var vessel in VesselCommon.GetSecondaryVessels().Concat(new[] { FlightGlobals.ActiveVessel }).ToArray())
                    VesselProtoSystem.Singleton.MessageSender.SendVesselAtOnce(vessel, "Quicksave");
            MessageSender.SendPlace(id, TimeSyncSystem.UniversalTime, place);
        }

        private static PlayerPlace CurrentPlace()
        {
            if (HighLogic.LoadedScene == GameScenes.TRACKSTATION) return new PlayerPlace { Scene = PlaceScene.TrackingStation };
            if (!HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready || !FlightGlobals.ActiveVessel) return new PlayerPlace();
            return new PlayerPlace
            {
                Scene = PlaceScene.Flight, VesselId = FlightGlobals.ActiveVessel.id, Kerbal = AboardSystem.Singleton.OwnKerbal ?? "",
                Flies = !VesselCommon.IsSpectating
            };
        }

        public void ReturnTo(PlayerPlace place) => Homecoming.ReturnTo(place);

        public void StateChanged(GoBackInfo state)
        {
            if (State != null && state.Revision <= State.Revision) return;
            var before = State;
            State = state;
            if (before == null) return;
            if (state.State == GoBackState.GoingBack) Homecoming.Begin();
            else Homecoming.StayedHere();
            Announce(state, state.State == GoBackState.Proposed && (before.State != state.State || before.Id != state.Id));
        }

        private static void Announce(GoBackInfo state, bool isNewProposal)
        {
            if (isNewProposal && state.Proposer != Me) Show($"{state.Proposer} wants to go back to the last quicksave", 10);
            var players = string.Join(", ", state.NoticePlayers);
            switch (state.Notice)
            {
                case QuicksaveNotice.Saved:
                    Show($"{(players == Me ? "You" : players)} saved the game for everybody. Hold {GameSettings.QUICKLOAD.name} to come back here.", 5);
                    break;
                case QuicksaveNotice.NotSaved:
                    Show("The server could not save the game", 5);
                    break;
                case QuicksaveNotice.TooSoon:
                    Show("The game was saved a moment ago", 3);
                    break;
                case QuicksaveNotice.NoQuicksave:
                    Show($"There is no quicksave yet. {GameSettings.QUICKSAVE.name} makes one.", 5);
                    break;
                case QuicksaveNotice.Declined:
                    Show($"{players} does not want to go back", 5);
                    break;
                case QuicksaveNotice.NoAnswer:
                    Show($"Nobody goes back: no answer from {players}", 5);
                    break;
                case QuicksaveNotice.Withdrawn when players != Me:
                    Show($"{players} does not want to go back any more", 5);
                    break;
                case QuicksaveNotice.SomebodyAway:
                    Show($"Only the host can go back now. Not here, but played since the quicksave: {players}", 8);
                    break;
                case QuicksaveNotice.NotPossible:
                    Show("The server cannot go back. Its window says why.", 5);
                    break;
            }
        }

        internal static void Show(string text, float seconds) => LunaScreenMsg.PostScreenMessage(text, seconds, ScreenMessageStyle.UPPER_CENTER);
    }
}
