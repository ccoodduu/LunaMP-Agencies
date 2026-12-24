using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.Aboard;
using LmpClient.Systems.Revert;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.TimeSync;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.Systems.Warp;
using LmpClient.VesselUtilities;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Quicksave;
using LmpCommon.Quicksave;
using System;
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

        private float? _pressedAt;
        private bool _ready;

        public override string SystemName { get; } = nameof(QuicksaveSystem);

        protected override bool AlwaysEnabled => true;

        /// <summary>The latest state from the server, or null before the first</summary>
        public GoBackInfo State { get; private set; }

        public Homecoming Homecoming { get; } = new Homecoming();

        private static GoBackText Text => LocalizationContainer.GoBackText;

        /// <summary>A player is on the way back to this vessel, and has no lock for it before getting there.</summary>
        public bool IsAwaited(Guid vessel) => State != null && State.Awaited.Contains(vessel) && (Homecoming.UnderWay || WarpSystem.Singleton.SharedWarp.StandsStill);

        private static string Me => SettingsSystem.CurrentSettings.PlayerName;

        public QuicksaveSystem()
        {
            SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, ReadAndHandleAllReceivedMessages));
            SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, CheckKeys));
            SetupRoutine(new RoutineDefinition(250, RoutineExecution.Update, CheckConnection));
        }

        public void Save() => MessageSender.SendRequest(QuicksaveAction.Save);

        public void Propose() => MessageSender.SendRequest(QuicksaveAction.Propose);

        /// <summary>The server saves for a revert, and the launch does not wait for it.</summary>
        public void TellLaunch(int launch, string craft) => MessageSender.SendRequest(QuicksaveAction.Launch, launch, craft);

        public void ProposeRevert(int launch) => MessageSender.SendRequest(QuicksaveAction.Revert, launch);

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
                Show(string.Format(Text.HoldKey, GameSettings.QUICKLOAD.name), HoldSeconds);
            }

            if (!GameSettings.QUICKLOAD.GetKey()) _pressedAt = null;
            if (Time.realtimeSinceStartup - _pressedAt < HoldSeconds || _pressedAt == null) return;
            _pressedAt = null;
            Propose();
        }

        /// <summary>The server is about to save, and only the games know exactly where everything is.</summary>
        public void Capture(int id)
        {
            var place = CurrentPlace();
            if (HighLogic.LoadedSceneIsFlight && FlightGlobals.ready && FlightGlobals.ActiveVessel && !VesselCommon.IsSpectating)
                foreach (var vessel in VesselCommon.GetSecondaryVessels().Concat(new[] { FlightGlobals.ActiveVessel }).ToArray())
                    VesselProtoSystem.Singleton.MessageSender.SendVesselAtOnce(vessel, "Quicksave");
            MessageSender.SendPlace(id, TimeSyncSystem.UniversalTime, place);
        }

        private PlayerPlace CurrentPlace()
        {
            if (Homecoming.Destination != null) return Homecoming.Destination;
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
            if (state.State == GoBackState.GoingBack) Homecoming.Begin(RevertSystem.Singleton.MyRevert(state));
            else Homecoming.StayedHere();
            Announce(state, state.State == GoBackState.Proposed && (before.State != state.State || before.Id != state.Id));
        }

        private static void Announce(GoBackInfo state, bool isNewProposal)
        {
            if (isNewProposal && state.Proposer != Me) Show(string.Format(state.Launch == 0 ? Text.WantsLast : Text.WantsRevert, state.Proposer), 10);
            var players = string.Join(", ", state.NoticePlayers);
            switch (state.Notice)
            {
                case QuicksaveNotice.Saved:
                    Show(string.Format(players == Me ? Text.YouSaved : Text.Saved, players, GameSettings.QUICKLOAD.name), 5);
                    break;
                case QuicksaveNotice.NotSaved:
                    Show(Text.NotSaved, 5);
                    break;
                case QuicksaveNotice.TooSoon:
                    Show(Text.TooSoon, 3);
                    break;
                case QuicksaveNotice.NoQuicksave:
                    Show(string.Format(Text.NoQuicksave, GameSettings.QUICKSAVE.name), 5);
                    break;
                case QuicksaveNotice.Declined:
                    Show(string.Format(Text.Declined, players), 5);
                    break;
                case QuicksaveNotice.NoAnswer:
                    Show(string.Format(Text.NoAnswer, players), 5);
                    break;
                case QuicksaveNotice.Withdrawn when players != Me:
                    Show(string.Format(Text.Withdrawn, players), 5);
                    break;
                case QuicksaveNotice.SomebodyAway:
                    Show(string.Format(Text.SomebodyAway, players), 8);
                    break;
                case QuicksaveNotice.NoLaunch:
                    Show(Text.NoLaunch, 8);
                    break;
                case QuicksaveNotice.OtherQuestion:
                    Show(Text.OtherQuestion, 5);
                    break;
                case QuicksaveNotice.NotPossible:
                    Show(Text.NotPossible, 5);
                    break;
            }
        }

        internal static void Show(string text, float seconds) => LunaScreenMsg.PostScreenMessage(text, seconds, ScreenMessageStyle.UPPER_CENTER);
    }
}
